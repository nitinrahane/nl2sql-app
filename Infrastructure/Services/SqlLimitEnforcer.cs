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
            : ApplyLimitClause(trimmed, maxRows);
    }

    private static string ApplyLimitClause(string sql, int maxRows)
    {
        if (TryFindTopLevelNumber(sql, "LIMIT", out var start, out var length, out var value))
        {
            if (value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            return sql;
        }

        if (TryFindFetchNumber(sql, out start, out length, out value))
        {
            if (value > maxRows)
                return sql[..start] + maxRows + sql[(start + length)..];
            return sql;
        }

        return sql + " LIMIT " + maxRows;
    }

    private static string ApplySqlServer(string sql, int maxRows)
    {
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
            var numberStart = SkipWhitespace(sql, index + "TOP".Length);
            var parenthesized = numberStart < sql.Length && sql[numberStart] == '(';
            if (parenthesized)
                numberStart = SkipWhitespace(sql, numberStart + 1);

            if (TryReadNumber(sql, numberStart, out var length, out var value) && value > maxRows)
                return sql[..numberStart] + maxRows + sql[(numberStart + length)..];

            return sql;
        }

        if (TryFindFetchNumber(sql, out var fetchStart, out var fetchLength, out var fetchValue))
        {
            if (fetchValue > maxRows)
                return sql[..fetchStart] + maxRows + sql[(fetchStart + fetchLength)..];
            return sql;
        }

        return sql[..index] + "TOP " + maxRows + " " + sql[index..];
    }

    private static bool TryFindTopLevelNumber(string sql, string keyword, out int start, out int length, out int value)
    {
        start = 0;
        length = 0;
        value = 0;
        foreach (var token in Scan(sql))
        {
            if (token.Depth != 0 || !token.Text.Equals(keyword, StringComparison.OrdinalIgnoreCase))
                continue;

            var numberStart = SkipWhitespace(sql, token.End);
            if (StartsWithWord(sql, numberStart, "ALL"))
            {
                start = numberStart;
                length = 3;
                value = int.MaxValue;
                return true;
            }

            if (TryReadNumber(sql, numberStart, out length, out value))
            {
                start = numberStart;
                return true;
            }
        }

        return false;
    }

    private static bool TryFindFetchNumber(string sql, out int start, out int length, out int value)
    {
        start = 0;
        length = 0;
        value = 0;
        var tokens = Scan(sql);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Depth != 0 || !tokens[i].Text.Equals("FETCH", StringComparison.OrdinalIgnoreCase))
                continue;

            for (var j = i + 1; j < tokens.Count && j <= i + 3; j++)
            {
                if (tokens[j].Depth != 0)
                    break;
                if (TryReadNumber(sql, tokens[j].Start, out length, out value))
                {
                    start = tokens[j].Start;
                    return true;
                }
            }
        }

        return false;
    }

    private static List<SqlToken> Scan(string sql)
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
                i = SkipQuoted(sql, i, c);
                continue;
            }

            if (c == '[')
            {
                i = SkipQuoted(sql, i, ']');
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

    private static int SkipQuoted(string sql, int index, char closer)
    {
        var quote = sql[index];
        index++;
        while (index < sql.Length)
        {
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
