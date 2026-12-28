using System.Text;
using System.Text.RegularExpressions;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Infrastructure.Services;

public class SchemaPromptService
{
    public const int FullSchemaCharBudget = 16000;
    public const int MaxDetailedTables = 16;

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "are", "but", "not", "you", "all", "can", "had",
        "her", "was", "one", "our", "out", "has", "have", "from", "been", "some",
        "them", "than", "its", "over", "also", "that", "with", "this", "will",
        "each", "make", "like", "long", "look", "many", "most", "only", "come",
        "show", "give", "get", "what", "which", "how", "who", "where", "when",
        "much", "more", "list", "find", "display", "tell", "about", "generated",
        "did", "does", "into", "per", "any"
    };

    private static readonly Dictionary<string, string[]> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["revenue"] = ["amount", "total", "price", "revenue", "sales"],
        ["sales"] = ["amount", "total", "price", "sales", "order"],
        ["spend"] = ["amount", "cost", "price"],
        ["customer"] = ["customer", "client", "buyer"],
        ["customers"] = ["customer", "client", "buyer"],
        ["order"] = ["order"],
        ["orders"] = ["order"],
        ["product"] = ["product", "item"],
        ["products"] = ["product", "item"],
        ["completed"] = ["status", "completed"],
        ["segment"] = ["segment"],
        ["category"] = ["category"]
    };

    public string FormatForQuestion(SchemaInfo schema, string? question)
    {
        var full = FormatDetailed(schema, schema.Tables, scoped: false);
        if (full.Length <= FullSchemaCharBudget || string.IsNullOrWhiteSpace(question))
        {
            return full.Length <= FullSchemaCharBudget
                ? full
                : FormatScoped(schema, SelectOverviewTables(schema), questionScoped: false);
        }

        var selected = SelectRelevantTables(schema, question);
        return FormatScoped(schema, selected, questionScoped: true);
    }

    public string FormatOverview(SchemaInfo schema)
    {
        var full = FormatDetailed(schema, schema.Tables, scoped: false);
        if (full.Length <= FullSchemaCharBudget)
            return full;

        return FormatScoped(schema, SelectOverviewTables(schema), questionScoped: false);
    }

    private static List<TableInfo> SelectRelevantTables(SchemaInfo schema, string question)
    {
        var keywords = ExpandKeywords(question);
        var scored = schema.Tables
            .Select(table => (table, score: Score(table, keywords), named: NamesWholeTable(table, keywords)))
            .Where(item => item.score > 0)
            .OrderByDescending(item => item.named)
            .ThenByDescending(item => item.score)
            .ThenBy(item => item.table.Schema)
            .ThenBy(item => item.table.Name)
            .Select(item => item.table)
            .ToList();

        if (scored.Count == 0)
            return SelectOverviewTables(schema);

        return SelectWithNeighbors(schema, scored);
    }

    private static bool NamesWholeTable(TableInfo table, IReadOnlyCollection<string> keywords) =>
        keywords.Any(keyword => table.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase));

    private static List<TableInfo> SelectWithNeighbors(SchemaInfo schema, List<TableInfo> scored)
    {
        var selected = new List<TableInfo>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var table in scored)
        {
            if (selected.Count >= MaxDetailedTables)
                break;
            if (!names.Add(TableKey(table)))
                continue;

            selected.Add(table);
            foreach (var fk in table.ForeignKeys)
            {
                foreach (var parent in ResolveReferencedTables(schema, fk))
                {
                    if (selected.Count >= MaxDetailedTables)
                        break;
                    if (names.Add(TableKey(parent)))
                        selected.Add(parent);
                }
            }
        }

        foreach (var table in schema.Tables)
        {
            if (selected.Count >= MaxDetailedTables)
                break;
            if (names.Contains(TableKey(table)))
                continue;
            if (table.ForeignKeys.Any(fk => ResolveReferencedTables(schema, fk).Any(parent => names.Contains(TableKey(parent)))))
            {
                names.Add(TableKey(table));
                selected.Add(table);
            }
        }

        return selected;
    }

    private static List<TableInfo> SelectOverviewTables(SchemaInfo schema)
    {
        var related = schema.Tables
            .Where(table => table.ForeignKeys.Count > 0 || schema.Tables.Any(other =>
                other.ForeignKeys.Any(fk => ResolveReferencedTables(schema, fk).Any(parent => TableKey(parent) == TableKey(table)))))
            .Take(MaxDetailedTables)
            .ToList();

        return related.Count > 0 ? related : schema.Tables.Take(MaxDetailedTables).ToList();
    }

    private static int Score(TableInfo table, IReadOnlyCollection<string> keywords)
    {
        var score = 0;
        var tableParts = SplitIdentifier(table.Name);
        var schemaParts = SplitIdentifier(table.Schema);

        foreach (var keyword in keywords)
        {
            if (table.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase) || tableParts.Contains(keyword))
                score += 40;
            else if (keyword.Length >= 4 && table.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                score += 8;

            foreach (var column in table.Columns)
            {
                var columnParts = SplitIdentifier(column.Name);
                if (column.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase) || columnParts.Contains(keyword))
                    score += 4;
                else if (keyword.Length >= 4 && column.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    score += 2;
            }
        }

        if (score == 0)
            return 0;

        foreach (var keyword in keywords)
        {
            if (schemaParts.Contains(keyword) || table.Schema.Equals(keyword, StringComparison.OrdinalIgnoreCase))
                score += 4;
        }

        return score;
    }

    private static List<string> ExpandKeywords(string question)
    {
        var raw = question
            .Split([' ', ',', '.', '?', '!', '(', ')', '[', ']', '{', '}', '\'', '"', '-', '_', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => token.Trim().ToLowerInvariant())
            .Where(token => token.Length > 2 && !StopWords.Contains(token));

        var keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in raw)
        {
            keywords.Add(token);
            if (token.EndsWith('s') && token.Length > 4)
                keywords.Add(token[..^1]);
            if (Synonyms.TryGetValue(token, out var mapped))
            {
                foreach (var synonym in mapped)
                    keywords.Add(synonym);
            }
        }

        return keywords.ToList();
    }

    private static string FormatScoped(SchemaInfo schema, List<TableInfo> detailed, bool questionScoped)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"DATABASE SCHEMA ({schema.Tables.Count} tables).");
        sb.AppendLine(questionScoped
            ? $"Detailed columns are included for the {detailed.Count} tables most relevant to this question, plus their foreign-key neighbors."
            : $"Detailed columns are included for {detailed.Count} related tables. The full catalog is listed by name.");
        sb.AppendLine("Use only tables and columns listed here. Other tables exist; their names are indexed below.");
        sb.AppendLine(new string('=', 50));
        var detailBudget = FullSchemaCharBudget;
        var included = new List<TableInfo>();
        foreach (var table in detailed)
        {
            var next = FormatDetailed(schema, included.Append(table), scoped: true);
            if (included.Count > 0 && next.Length > detailBudget)
                break;
            included.Add(table);
        }

        sb.Append(FormatDetailed(schema, included, scoped: true));
        if (included.Count < detailed.Count)
            sb.AppendLine($"\n({detailed.Count - included.Count} additional matched tables omitted to keep the prompt small.)");

        var detailedKeys = new HashSet<string>(included.Select(TableKey), StringComparer.Ordinal);
        var remaining = schema.Tables.Where(table => !detailedKeys.Contains(TableKey(table))).ToList();
        if (remaining.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("OTHER TABLES:");
            var omitted = 0;
            foreach (var group in remaining.GroupBy(table => table.Schema).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                var line = group.Key + ": " + string.Join(", ", group.Select(table => table.Name));
                if (sb.Length + line.Length > FullSchemaCharBudget * 2)
                {
                    omitted += group.Count();
                    continue;
                }
                sb.AppendLine(line);
            }
            if (omitted > 0)
                sb.AppendLine($"({omitted} table names omitted.)");
        }

        return sb.ToString();
    }

    private static string FormatDetailed(SchemaInfo schema, IEnumerable<TableInfo> tables, bool scoped)
    {
        var sb = new StringBuilder();
        if (!scoped)
        {
            sb.AppendLine($"DATABASE SCHEMA ({schema.Tables.Count} tables):");
            sb.AppendLine(new string('=', 50));
        }

        const int maxScopedColumns = 80;
        foreach (var table in tables)
        {
            sb.AppendLine($"\nTABLE: {table.Schema}.{table.Name}");
            sb.AppendLine("  COLUMNS:");
            var columns = scoped ? table.Columns.Take(maxScopedColumns) : table.Columns;
            foreach (var col in columns)
            {
                var pk = col.IsPrimaryKey ? " [PK]" : "";
                var nullable = col.IsNullable ? "NULL" : "NOT NULL";
                sb.AppendLine($"    - {col.Name} ({col.DataType}, {nullable}){pk}");
            }
            if (scoped && table.Columns.Count > maxScopedColumns)
                sb.AppendLine($"    - ({table.Columns.Count - maxScopedColumns} more columns omitted)");

            if (table.ForeignKeys.Count > 0)
            {
                sb.AppendLine("  FOREIGN KEYS:");
                foreach (var fk in table.ForeignKeys)
                {
                    var target = string.IsNullOrWhiteSpace(fk.ReferencedSchema)
                        ? fk.ReferencedTable
                        : $"{fk.ReferencedSchema}.{fk.ReferencedTable}";
                    sb.AppendLine($"    - {fk.Column} → {target}.{fk.ReferencedColumn}");
                }
            }
        }

        return sb.ToString();
    }

    private static List<TableInfo> ResolveReferencedTables(SchemaInfo schema, ForeignKeyInfo fk)
    {
        if (!string.IsNullOrWhiteSpace(fk.ReferencedSchema))
        {
            return schema.Tables
                .Where(table => table.Schema.Equals(fk.ReferencedSchema, StringComparison.OrdinalIgnoreCase)
                    && table.Name.Equals(fk.ReferencedTable, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var qualified = fk.ReferencedTable.Split('.', 2);
        if (qualified.Length == 2)
        {
            return schema.Tables
                .Where(table => table.Schema.Equals(qualified[0], StringComparison.OrdinalIgnoreCase)
                    && table.Name.Equals(qualified[1], StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return schema.Tables
            .Where(table => table.Name.Equals(fk.ReferencedTable, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static string TableKey(TableInfo table) => $"{table.Schema}\u001f{table.Name}";

    private static HashSet<string> SplitIdentifier(string name)
    {
        var parts = name.Split(['_', '-', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.ToLowerInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var part in Regex.Split(name, @"(?<=[a-z])(?=[A-Z])"))
        {
            if (part.Length > 0)
                parts.Add(part.ToLowerInvariant());
        }
        parts.Add(name.ToLowerInvariant());
        return parts;
    }
}
