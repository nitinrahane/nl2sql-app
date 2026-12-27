using System.Text;
using Nl2Sql.Core.Enums;
using Nl2Sql.Core.Interfaces;

namespace Nl2Sql.Infrastructure.Services;

public class SqlValidationService : ISqlValidationService
{
    private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "DROP", "DELETE", "UPDATE", "INSERT", "ALTER", "TRUNCATE", "CREATE", "GRANT", "REVOKE",
        "EXEC", "EXECUTE", "MERGE", "COPY", "CALL", "DO", "VACUUM", "COMMENT"
    };

    private static readonly HashSet<string> ForbiddenFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOAD_FILE", "PG_READ_FILE", "PG_LS_DIR", "XP_CMDSHELL", "SP_EXECUTESQL", "OPENROWSET", "OPENQUERY"
    };

    public bool ValidateQuery(string query, DatabaseType databaseType, out string errorMessage)
    {
        errorMessage = string.Empty;

        if (string.IsNullOrWhiteSpace(query))
        {
            errorMessage = "Query cannot be empty.";
            return false;
        }

        if (!TryTokenize(query, databaseType, out var tokens, out errorMessage))
        {
            return false;
        }

        if (tokens.Count == 0 || !tokens[0].Equals("SELECT", StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = "Query must start with SELECT";
            return false;
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token == ";")
            {
                if (i != tokens.Count - 1)
                {
                    errorMessage = "Query must be a single SELECT statement without comments.";
                    return false;
                }
                continue;
            }

            if (ForbiddenKeywords.Contains(token))
            {
                errorMessage = $"Query contains forbidden keyword: {token.ToUpperInvariant()}";
                return false;
            }

            if (ForbiddenFunctions.Contains(token))
            {
                errorMessage = "Query contains potentially dangerous operations";
                return false;
            }

            if (token.Equals("INTO", StringComparison.OrdinalIgnoreCase))
            {
                errorMessage = "Query contains potentially dangerous operations";
                return false;
            }
        }

        return true;
    }

    private static bool TryTokenize(string query, DatabaseType databaseType, out List<string> tokens, out string errorMessage)
    {
        tokens = new List<string>();
        errorMessage = string.Empty;
        var i = 0;

        while (i < query.Length)
        {
            var c = query[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '-' && i + 1 < query.Length && query[i + 1] == '-')
            {
                errorMessage = "Query must be a single SELECT statement without comments.";
                return false;
            }

            if (c == '/' && i + 1 < query.Length && query[i + 1] == '*')
            {
                errorMessage = "Query must be a single SELECT statement without comments.";
                return false;
            }

            if (c == '\'' || (databaseType == DatabaseType.MySql && c == '"'))
            {
                if (!SkipQuoted(query, ref i, c, databaseType == DatabaseType.MySql))
                {
                    errorMessage = "Query contains an unterminated string.";
                    return false;
                }
                continue;
            }

            if (c == '"' || c == '`' || c == '[')
            {
                var closer = c == '[' ? ']' : c;
                if (!SkipQuoted(query, ref i, closer == ']' ? '[' : c, allowBackslash: false, closer))
                {
                    errorMessage = "Query contains an unterminated identifier.";
                    return false;
                }
                continue;
            }

            if (c == '$' && databaseType == DatabaseType.PostgreSql)
            {
                if (!SkipDollarQuote(query, ref i))
                {
                    errorMessage = "Query contains an unterminated string.";
                    return false;
                }
                continue;
            }

            if (c == ';')
            {
                tokens.Add(";");
                i++;
                continue;
            }

            if (IsIdentifierStart(c))
            {
                var start = i;
                i++;
                while (i < query.Length && IsIdentifierPart(query[i])) i++;
                tokens.Add(query[start..i]);
                continue;
            }

            tokens.Add(c.ToString());
            i++;
        }

        return true;
    }

    private static bool SkipQuoted(string query, ref int index, char quote, bool allowBackslash, char? closer = null)
    {
        var end = closer ?? quote;
        index++;
        while (index < query.Length)
        {
            var c = query[index];
            if (allowBackslash && c == '\\' && index + 1 < query.Length)
            {
                index += 2;
                continue;
            }
            if (c == end)
            {
                if (closer == null && index + 1 < query.Length && query[index + 1] == quote)
                {
                    index += 2;
                    continue;
                }
                index++;
                return true;
            }
            index++;
        }
        return false;
    }

    private static bool SkipDollarQuote(string query, ref int index)
    {
        var start = index;
        index++;
        var tag = new StringBuilder();
        while (index < query.Length && query[index] != '$' && (char.IsLetterOrDigit(query[index]) || query[index] == '_'))
        {
            tag.Append(query[index]);
            index++;
        }
        if (index >= query.Length || query[index] != '$')
        {
            index = start;
            return true;
        }

        var delimiter = "$" + tag + "$";
        index++;
        var close = query.IndexOf(delimiter, index, StringComparison.Ordinal);
        if (close < 0) return false;
        index = close + delimiter.Length;
        return true;
    }

    private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';
    private static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$';
}
