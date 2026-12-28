using Nl2Sql.Core.Enums;

namespace Nl2Sql.Infrastructure.Services;

public static class SqlLimitEnforcer
{
    public const int MaxRows = 500;

    public static string Apply(string sql, DatabaseType databaseType, int maxRows = MaxRows)
    {
        var trimmed = sql.Trim().TrimEnd(';').Trim();
        if (trimmed.Length == 0)
            return sql;

        return databaseType == DatabaseType.SqlServer
            ? ApplySqlServer(trimmed, maxRows)
            : ApplyLimitClause(trimmed, maxRows, databaseType);
    }

    public static string ApplyForExecution(string sql, DatabaseType databaseType)
    {
        if (TryGetExplicitLimit(sql, databaseType, out var limit) && limit <= MaxRows)
            return Apply(sql, databaseType, MaxRows);

        return Apply(sql, databaseType, MaxRows + 1);
    }

    private static string ApplyLimitClause(string sql, int maxRows, DatabaseType databaseType)
    {
        if (TryFindLimit(sql, databaseType, out var start, out var length, out var value, out var present))
        {
            if (present && value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            if (present)
                return sql;
            return sql;
        }

        if (TryFindFetchNumber(sql, databaseType, out start, out length, out value))
        {
            if (value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            return sql;
        }

        return sql + " LIMIT " + maxRows;
    }

    private static string ApplySqlServer(string sql, int maxRows)
    {
        if (HasTopLevelSetOperator(sql, DatabaseType.SqlServer))
            return LimitSqlServerSet(sql, maxRows);

        var index = SkipWhitespace(sql, 0);
        if (!StartsWithWord(sql, index, "SELECT"))
            return sql;

        index = SkipWhitespace(sql, index + "SELECT".Length);
        if (StartsWithWord(sql, index, "DISTINCT"))
            index = SkipWhitespace(sql, index + "DISTINCT".Length);
        else if (StartsWithWord(sql, index, "ALL"))
            index = SkipWhitespace(sql, index + "ALL".Length);

        if (StartsWithWord(sql, index, "TOP"))
        {
            if (TryReadTopCount(sql, index, out var start, out var length, out var value) && value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            return sql;
        }

        if (TryFindFetchNumber(sql, DatabaseType.SqlServer, out var fetchStart, out var fetchLength, out var fetchValue))
        {
            if (fetchValue > maxRows)
                return sql[..fetchStart] + maxRows + sql[(fetchStart + fetchLength)..];
            return sql;
        }

        if (HasTopLevelKeyword(sql, DatabaseType.SqlServer, "OFFSET"))
            return sql + " FETCH NEXT " + maxRows + " ROWS ONLY";

        return sql[..index] + "TOP " + maxRows + " " + sql[index..];
    }

    private static string LimitSqlServerSet(string sql, int maxRows)
    {
        if (TryFindFetchNumber(sql, DatabaseType.SqlServer, out var start, out var length, out var value))
        {
            if (value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            return sql;
        }

        if (HasTopLevelKeyword(sql, DatabaseType.SqlServer, "ORDER"))
            return sql + " OFFSET 0 ROWS FETCH NEXT " + maxRows + " ROWS ONLY";

        return "SELECT TOP " + maxRows + " * FROM (" + sql + ") AS datalens_row_cap";
    }

    private static bool TryGetExplicitLimit(string sql, DatabaseType databaseType, out int limit)
    {
        limit = 0;
        var trimmed = sql.Trim().TrimEnd(';').Trim();
        if (databaseType == DatabaseType.SqlServer)
        {
            var index = SkipWhitespace(trimmed, 0);
            if (StartsWithWord(trimmed, index, "SELECT"))
            {
                index = SkipWhitespace(trimmed, index + "SELECT".Length);
                if (StartsWithWord(trimmed, index, "DISTINCT") || StartsWithWord(trimmed, index, "ALL"))
                    index = SkipWhitespace(trimmed, index + (StartsWithWord(trimmed, index, "DISTINCT") ? "DISTINCT".Length : "ALL".Length));
                if (StartsWithWord(trimmed, index, "TOP") && TryReadTopCount(trimmed, index, out _, out _, out limit))
                    return true;
            }
        }
        else if (TryFindLimit(trimmed, databaseType, out _, out _, out limit, out var present) && present)
        {
            return true;
        }

        return TryFindFetchNumber(trimmed, databaseType, out _, out _, out limit);
    }

    private static bool TryFindLimit(string sql, DatabaseType databaseType, out int start, out int length, out int value, out bool present)
    {
        start = 0;
        length = 0;
        value = 0;
        present = false;
        foreach (var token in Scan(sql, databaseType))
        {
            if (token.Depth != 0 || !token.Text.Equals("LIMIT", StringComparison.OrdinalIgnoreCase))
                continue;

            present = true;
            var cursor = SkipWhitespace(sql, token.End);
            if (cursor < sql.Length && sql[cursor] == '(')
                cursor = SkipWhitespace(sql, cursor + 1);

            if (StartsWithWord(sql, cursor, "ALL"))
            {
                start = cursor;
                length = 3;
                value = int.MaxValue;
                return true;
            }

            if (!TryReadNumber(sql, cursor, out length, out value))
                return true;

            start = cursor;
            if (databaseType == DatabaseType.MySql)
            {
                var afterFirst = SkipWhitespace(sql, cursor + length);
                if (afterFirst < sql.Length && sql[afterFirst] == ',')
                {
                    var countStart = SkipWhitespace(sql, afterFirst + 1);
                    if (countStart < sql.Length && sql[countStart] == '(')
                        countStart = SkipWhitespace(sql, countStart + 1);
                    if (TryReadNumber(sql, countStart, out length, out value))
                        start = countStart;
                }
            }

            return true;
        }

        return false;
    }

    private static bool TryReadTopCount(string sql, int topIndex, out int start, out int length, out int value)
    {
        start = 0;
        length = 0;
        value = 0;
        var cursor = SkipWhitespace(sql, topIndex + "TOP".Length);
        if (cursor < sql.Length && sql[cursor] == '(')
            cursor = SkipWhitespace(sql, cursor + 1);
        if (!TryReadNumber(sql, cursor, out length, out value))
            return false;

        var afterNumber = SkipWhitespace(sql, cursor + length);
        if (afterNumber < sql.Length && sql[afterNumber] is '+' or '-' or '*' or '/' or '%' or '.')
            return false;

        var after = afterNumber;
        if (after < sql.Length && sql[after] == ')')
            after = SkipWhitespace(sql, after + 1);
        if (StartsWithWord(sql, after, "PERCENT"))
            return false;
        if (after < sql.Length && sql[after] is '+' or '-' or '*' or '/' or '%')
            return false;

        start = cursor;
        return true;
    }

    private static bool TryFindFetchNumber(string sql, DatabaseType databaseType, out int start, out int length, out int value)
    {
        start = 0;
        length = 0;
        value = 0;
        foreach (var token in Scan(sql, databaseType))
        {
            if (token.Depth != 0 || !token.Text.Equals("FETCH", StringComparison.OrdinalIgnoreCase))
                continue;

            var cursor = SkipWhitespace(sql, token.End);
            if (StartsWithWord(sql, cursor, "FIRST") || StartsWithWord(sql, cursor, "NEXT"))
                cursor = SkipWhitespace(sql, cursor + (StartsWithWord(sql, cursor, "FIRST") ? "FIRST".Length : "NEXT".Length));

            if (TryReadNumber(sql, cursor, out length, out value))
            {
                start = cursor;
                return true;
            }
        }

        return false;
    }

    private static bool HasTopLevelSetOperator(string sql, DatabaseType databaseType) =>
        HasTopLevelKeyword(sql, databaseType, "UNION") || HasTopLevelKeyword(sql, databaseType, "INTERSECT") || HasTopLevelKeyword(sql, databaseType, "EXCEPT");

    private static bool HasTopLevelKeyword(string sql, DatabaseType databaseType, string keyword) =>
        Scan(sql, databaseType).Any(token => token.Depth == 0 && token.Text.Equals(keyword, StringComparison.OrdinalIgnoreCase));

    private static List<SqlToken> Scan(string sql, DatabaseType databaseType)
    {
        var tokens = new List<SqlToken>();
        var depth = 0;
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c is '\'' or '"' or '`')
            {
                var backslash = databaseType == DatabaseType.MySql && c is '\'' or '"';
                i = SkipQuoted(sql, i, c, backslash);
                continue;
            }

            if (c == '[')
            {
                i = SkipQuoted(sql, i, ']', allowBackslash: false);
                continue;
            }

            if (c == '$' && databaseType == DatabaseType.PostgreSql)
            {
                i = SkipDollar(sql, i);
                continue;
            }

            if (c == '(')
            {
                depth++;
                i++;
                continue;
            }

            if (c == ')')
            {
                depth = Math.Max(0, depth - 1);
                i++;
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                i++;
                while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_'))
                    i++;
                tokens.Add(new SqlToken(sql[start..i], start, i, depth));
                continue;
            }

            i++;
        }

        return tokens;
    }

    private static int SkipDollar(string sql, int index)
    {
        var start = index;
        index++;
        while (index < sql.Length && (char.IsLetterOrDigit(sql[index]) || sql[index] == '_'))
            index++;
        if (index >= sql.Length || sql[index] != '$')
            return start + 1;

        var delimiter = sql[start..(index + 1)];
        var close = sql.IndexOf(delimiter, index + 1, StringComparison.Ordinal);
        return close < 0 ? sql.Length : close + delimiter.Length;
    }

    private static int SkipQuoted(string sql, int index, char closer, bool allowBackslash)
    {
        var quote = sql[index];
        index++;
        while (index < sql.Length)
        {
            if (allowBackslash && sql[index] == '\\' && index + 1 < sql.Length)
            {
                index += 2;
                continue;
            }
            if (sql[index] == closer)
            {
                if (closer == quote && index + 1 < sql.Length && sql[index + 1] == quote)
                {
                    index += 2;
                    continue;
                }
                return index + 1;
            }
            index++;
        }
        return index;
    }

    private static bool TryReadNumber(string sql, int start, out int length, out int value)
    {
        length = 0;
        value = 0;
        if (start >= sql.Length || !char.IsDigit(sql[start]))
            return false;

        var end = start;
        while (end < sql.Length && char.IsDigit(sql[end]))
            end++;

        length = end - start;
        return int.TryParse(sql[start..end], out value);
    }

    private static int SkipWhitespace(string sql, int index)
    {
        while (index < sql.Length && char.IsWhiteSpace(sql[index]))
            index++;
        return index;
    }

    private static bool StartsWithWord(string sql, int index, string word)
    {
        if (index + word.Length > sql.Length)
            return false;
        if (!sql.AsSpan(index, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
            return false;
        var after = index + word.Length;
        return after == sql.Length || !(char.IsLetterOrDigit(sql[after]) || sql[after] == '_');
    }

    private readonly record struct SqlToken(string Text, int Start, int End, int Depth);
}
