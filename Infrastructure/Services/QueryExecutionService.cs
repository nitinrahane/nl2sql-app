using System.Diagnostics;
using Dapper;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Infrastructure.Services;

public class QueryExecutionService : IQueryExecutionService
{
    private readonly IDatabaseConnectionFactory _connectionFactory;
    private const int DefaultTimeoutSeconds = 60;
    private const int MaxRowCount = SqlLimitEnforcer.MaxRows;
    private const int MaxCellChars = 2000;

    public QueryExecutionService(IDatabaseConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<QueryResult> ExecuteQueryAsync(string query, DatabaseConfig config)
    {
        var limitedSql = SqlLimitEnforcer.Apply(query, config.Type, SqlLimitEnforcer.MaxRows + 1);
        using var connection = _connectionFactory.CreateConnection(config.Type, config.ConnectionString);
        if (connection is not System.Data.Common.DbConnection dbConnection)
        {
            throw new InvalidOperationException("Database connection must support streaming reads.");
        }

        var stopwatch = Stopwatch.StartNew();
        var dataList = new List<dynamic>();
        var truncated = false;

        await foreach (var row in dbConnection.QueryUnbufferedAsync(limitedSql, commandTimeout: DefaultTimeoutSeconds))
        {
            if (dataList.Count >= MaxRowCount)
            {
                truncated = true;
                break;
            }
            dataList.Add(CapRow(row));
        }

        stopwatch.Stop();

        var columns = new List<string>();
        if (dataList.Count > 0)
        {
            var firstRow = (IDictionary<string, object>)dataList[0];
            columns = firstRow.Keys.ToList();
        }

        return new QueryResult
        {
            Data = dataList,
            RowCount = dataList.Count,
            ExecutionTimeMs = stopwatch.ElapsedMilliseconds,
            Columns = columns,
            TotalRowCount = truncated ? null : dataList.Count,
            IsTruncated = truncated
        };
    }

    private static Dictionary<string, object?> CapRow(dynamic row)
    {
        var source = (IDictionary<string, object>)row;
        var capped = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in source)
            capped[pair.Key] = CapValue(pair.Value);
        return capped;
    }

    private static object? CapValue(object? value)
    {
        if (value is string text && text.Length > MaxCellChars)
            return text[..MaxCellChars] + "…";
        if (value is byte[] bytes)
            return $"[{bytes.Length} bytes]";
        return value;
    }
}
