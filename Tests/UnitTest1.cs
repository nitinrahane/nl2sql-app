using Nl2Sql.Core.Enums;
using Nl2Sql.Infrastructure.Services;

namespace Nl2Sql.Tests;

public class SqlValidationServiceTests
{
    private readonly SqlValidationService _sut = new();

    [Theory]
    [InlineData("SELECT * FROM customers")]
    [InlineData("  select id, name from customers where city = 'Mumbai'")]
    public void ValidateQuery_AllowsSelect(string sql)
    {
        var ok = _sut.ValidateQuery(sql, DatabaseType.PostgreSql, out var error);
        Assert.True(ok, error);
        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData("DELETE FROM customers")]
    [InlineData("DROP TABLE customers")]
    [InlineData("INSERT INTO customers (name) VALUES ('x')")]
    [InlineData("UPDATE customers SET name = 'x'")]
    public void ValidateQuery_BlocksWrites(string sql)
    {
        var ok = _sut.ValidateQuery(sql, DatabaseType.PostgreSql, out var error);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
