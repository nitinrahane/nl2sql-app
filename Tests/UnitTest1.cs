using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Enums;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Data;
using Nl2Sql.Infrastructure.Services;

namespace Nl2Sql.Tests;

public class SqlValidationServiceTests
{
    private readonly SqlValidationService _sut = new();

    [Theory]
    [InlineData("SELECT * FROM customers")]
    [InlineData("  select id, name from customers where city = 'Mumbai'")]
    [InlineData("SELECT ';' AS marker")]
    [InlineData("SELECT '--' AS marker")]
    [InlineData("SELECT 'copy' AS label")]
    [InlineData("SELECT 'DELETE' AS action")]
    [InlineData("SELECT * FROM customers;")]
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
    [InlineData("SELECT * FROM customers; DROP TABLE customers")]
    [InlineData("SELECT * FROM customers -- comment")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("COPY customers TO STDOUT")]
    public void ValidateQuery_BlocksUnsafeSql(string sql)
    {
        var ok = _sut.ValidateQuery(sql, DatabaseType.PostgreSql, out var error);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

public class LargeDatabaseReadinessTests
{
    [Fact]
    public void SmallSchema_IsSentInFull()
    {
        var schema = new SchemaInfo
        {
            Tables =
            {
                Table("public", "customers", ["id", "name"], [])
            }
        };

        var prompt = new SchemaPromptService().FormatForQuestion(schema, "How many customers are there?");

        Assert.Contains("TABLE: public.customers", prompt);
        Assert.DoesNotContain("OTHER TABLES:", prompt);
    }

    [Fact]
    public void LargeSchema_SendsQuestionTablesAndHidesArchiveColumns()
    {
        var schema = LargeSchema();
        var prompt = new SchemaPromptService().FormatForQuestion(
            schema,
            "Which customer segment generated the most completed-order revenue?");

        Assert.True(prompt.Length < SchemaPromptService.FullSchemaCharBudget * 2, $"prompt was {prompt.Length} chars");
        Assert.Contains("TABLE: crm.customers", prompt);
        Assert.Contains("TABLE: sales.orders", prompt);
        Assert.Contains("segment", prompt);
        Assert.Contains("total_amount", prompt);
        Assert.Contains("OTHER TABLES:", prompt);
        Assert.DoesNotContain("TABLE: sales.archive_001", prompt);
        Assert.DoesNotContain("metric_18", prompt);
    }

    [Fact]
    public void LargeSchemaOverview_StaysWithinPromptBudget()
    {
        var overview = new SchemaPromptService().FormatOverview(LargeSchema());
        Assert.True(overview.Length < 20000, $"overview was {overview.Length} chars");
        Assert.Contains("crm.customers", overview);
        Assert.Contains("archive_040", overview);
    }

    [Theory]
    [InlineData(DatabaseType.PostgreSql, "SELECT * FROM sales.order_items", "SELECT * FROM sales.order_items LIMIT 500")]
    [InlineData(DatabaseType.PostgreSql, "SELECT * FROM sales.orders LIMIT 20", "SELECT * FROM sales.orders LIMIT 20")]
    [InlineData(DatabaseType.PostgreSql, "SELECT * FROM sales.orders LIMIT 5000", "SELECT * FROM sales.orders LIMIT 500")]
    [InlineData(DatabaseType.PostgreSql, "SELECT * FROM (SELECT id FROM sales.orders LIMIT 20) s", "SELECT * FROM (SELECT id FROM sales.orders LIMIT 20) s LIMIT 500")]
    [InlineData(DatabaseType.MySql, "SELECT id FROM orders;", "SELECT id FROM orders LIMIT 500")]
    [InlineData(DatabaseType.SqlServer, "SELECT id FROM orders", "SELECT TOP 500 id FROM orders")]
    [InlineData(DatabaseType.SqlServer, "SELECT DISTINCT city FROM customers", "SELECT DISTINCT TOP 500 city FROM customers")]
    [InlineData(DatabaseType.SqlServer, "SELECT TOP 5000 id FROM orders", "SELECT TOP 500 id FROM orders")]
    [InlineData(DatabaseType.PostgreSql, "SELECT id FROM sales.orders FETCH FIRST 20 ROWS ONLY", "SELECT id FROM sales.orders FETCH FIRST 20 ROWS ONLY")]
    [InlineData(DatabaseType.PostgreSql, "SELECT id FROM sales.orders LIMIT (20)", "SELECT id FROM sales.orders LIMIT (20)")]
    [InlineData(DatabaseType.MySql, "SELECT id FROM orders LIMIT 10, 5000", "SELECT id FROM orders LIMIT 10, 500")]
    [InlineData(DatabaseType.SqlServer, "SELECT id FROM orders ORDER BY id OFFSET 10 ROWS", "SELECT id FROM orders ORDER BY id OFFSET 10 ROWS FETCH NEXT 500 ROWS ONLY")]
    [InlineData(DatabaseType.SqlServer, "SELECT id FROM orders UNION SELECT id FROM archived", "SELECT TOP 500 * FROM (SELECT id FROM orders UNION SELECT id FROM archived) AS datalens_row_cap")]
    [InlineData(DatabaseType.MySql, "SELECT id FROM orders LIMIT 1000, 20", "SELECT id FROM orders LIMIT 1000, 20")]
    [InlineData(DatabaseType.SqlServer, "SELECT TOP (1000 / 100) id FROM orders", "SELECT TOP (1000 / 100) id FROM orders")]
    [InlineData(DatabaseType.PostgreSql, "SELECT $$LIMIT 1000$$ AS m FROM sales.order_items", "SELECT $$LIMIT 1000$$ AS m FROM sales.order_items LIMIT 500")]
    [InlineData(DatabaseType.MySql, "SELECT 'a\\' LIMIT 1000 ' AS m FROM sales.order_items", "SELECT 'a\\' LIMIT 1000 ' AS m FROM sales.order_items LIMIT 500")]
    public void RowLimit_IsApplied(DatabaseType type, string sql, string expected)
    {
        Assert.Equal(expected, SqlLimitEnforcer.Apply(sql, type));
    }

    [Fact]
    public void NamedTable_OutranksArchiveTablesWithMatchingColumns()
    {
        var schema = new SchemaInfo();
        schema.Tables.Add(Table("public", "orders", ["id", "total"], []));
        for (var i = 1; i <= 16; i++)
            schema.Tables.Add(Table("public", $"orders_archive_{i:00}", ["id", "order_ref_a", "order_ref_b"], []));
        schema.Tables.Add(Table("public", "customers", ["id", "name"], []));
        while (schema.Tables.Count < 40)
            schema.Tables.Add(Table("public", $"filler_{schema.Tables.Count:00}", Enumerable.Range(1, 30).Select(n => $"wide_column_{n}").ToList(), []));
        schema.TotalTableCount = schema.Tables.Count;

        var prompt = new SchemaPromptService().FormatForQuestion(schema, "show me the orders");

        Assert.Contains("TABLE: public.orders\n", prompt);
        Assert.Contains("    - total", prompt);
    }

    [Fact]
    public void ForeignKeyParent_StaysDetailedWhenManyTablesMatch()
    {
        var schema = new SchemaInfo();
        schema.Tables.Add(Table("sales", "customers", ["id", "segment"], []));
        for (var i = 1; i <= 16; i++)
        {
            schema.Tables.Add(Table(
                "sales",
                $"order_fact_{i:00}",
                ["id", "customer_id", "amount"],
                [("customer_id", "customers", "id")]));
        }
        schema.Tables.Add(Table("sales", "notes", ["id", "body"], []));
        while (schema.Tables.Count < 30)
            schema.Tables.Add(Table("sales", $"filler_{schema.Tables.Count:00}", ["id", "note"], []));
        schema.TotalTableCount = schema.Tables.Count;

        var prompt = new SchemaPromptService().FormatForQuestion(schema, "order amount by customer");

        Assert.Contains("TABLE: sales.customers", prompt);
        Assert.Contains("segment", prompt);
    }

    [Fact]
    public void ExecutionLimit_ProbesOneExtraRowWhenTheQueryHasNoLimit()
    {
        Assert.Equal(
            "SELECT id FROM sales.order_items LIMIT 501",
            SqlLimitEnforcer.ApplyForExecution("SELECT id FROM sales.order_items", DatabaseType.PostgreSql));
        Assert.Equal(
            "SELECT id FROM sales.orders LIMIT 20",
            SqlLimitEnforcer.ApplyForExecution("SELECT id FROM sales.orders LIMIT 20", DatabaseType.PostgreSql));
    }

    private static SchemaInfo LargeSchema()
    {
        var schema = new SchemaInfo();
        schema.Tables.Add(Table("crm", "customers", ["id", "name", "city", "segment", "signup_date"], []));
        schema.Tables.Add(Table("sales", "orders", ["id", "customer_id", "order_date", "status", "total_amount"],
            [("customer_id", "customers", "id")]));
        schema.Tables.Add(Table("sales", "order_items", ["id", "order_id", "product_id", "quantity", "line_amount"],
            [("order_id", "orders", "id"), ("product_id", "products", "id")]));
        schema.Tables.Add(Table("catalog", "products", ["id", "name", "category", "unit_price"], []));

        var archiveColumns = new List<string> { "id" };
        for (var i = 1; i <= 18; i++)
        {
            archiveColumns.Add($"metric_{i}");
            archiveColumns.Add($"label_{i}");
        }

        foreach (var schemaName in new[] { "sales", "catalog", "crm", "finance", "ops", "hr" })
        {
            for (var i = 1; i <= 40; i++)
                schema.Tables.Add(Table(schemaName, $"archive_{i:000}", archiveColumns, []));
        }

        schema.TotalTableCount = schema.Tables.Count;
        return schema;
    }

    private static TableInfo Table(string schema, string name, IEnumerable<string> columns, IEnumerable<(string Column, string Table, string Referenced)> foreignKeys)
    {
        return new TableInfo
        {
            Schema = schema,
            Name = name,
            Columns = columns.Select(column => new ColumnInfo { Name = column, DataType = "text" }).ToList(),
            ForeignKeys = foreignKeys.Select(fk => new ForeignKeyInfo
            {
                Column = fk.Column,
                ReferencedTable = fk.Table,
                ReferencedColumn = fk.Referenced
            }).ToList()
        };
    }
}

public class EncryptionServiceTests
{
    [Fact]
    public void Constructor_RequiresKeyOutsideDevelopment()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Production"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => new EncryptionService(config));
    }

    [Fact]
    public void EncryptDecrypt_RoundTrips()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Development"
            })
            .Build();

        var sut = new EncryptionService(config);
        var cipher = sut.Encrypt("Host=localhost;Password=secret");
        Assert.NotEqual("Host=localhost;Password=secret", cipher);
        Assert.Equal("Host=localhost;Password=secret", sut.Decrypt(cipher));
    }
}

public class BudgetServiceTests
{
    [Fact]
    public async Task RecordAsync_TracksDailyUsage()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.OpenConnectionAsync();
        await context.Database.EnsureCreatedAsync();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Budget:DailyTokenLimit"] = "100"
            })
            .Build();

        var sut = new BudgetService(context, config);
        Assert.True(await sut.HasCapacityAsync("user_1"));

        await sut.RecordAsync("user_1", 40, 20);
        var status = await sut.GetStatusAsync("user_1");

        Assert.Equal(100, status.DailyLimit);
        Assert.Equal(60, status.UsedToday);
        Assert.Equal(40, status.RemainingToday);
    }

    [Fact]
    public async Task TryReserveAsync_BlocksConcurrentOverspend()
    {
        var path = Path.Combine(Path.GetTempPath(), $"budget-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={path}")
            .Options;

        await using (var setup = new AppDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Budget:DailyTokenLimit"] = "100"
            })
            .Build();

        await using var firstContext = new AppDbContext(options);
        await using var secondContext = new AppDbContext(options);
        var first = new BudgetService(firstContext, config);
        var second = new BudgetService(secondContext, config);

        var reservations = await Task.WhenAll(
            first.TryReserveAsync("user_1", 80),
            second.TryReserveAsync("user_1", 80));

        Assert.Equal(1, reservations.Count(r => r.Accepted));

        var accepted = reservations.Single(r => r.Accepted);
        await first.SettleAsync("user_1", accepted.ReservedTokens, 30, 10);
        var status = await first.GetStatusAsync("user_1");
        Assert.Equal(40, status.UsedToday);
        Assert.Equal(0, status.ReservedToday);
        Assert.Equal(60, status.RemainingToday);
    }
}

public class SessionContextServiceTests
{
    [Fact]
    public void TrySave_RejectsWritesFromBeforeRefresh()
    {
        var sessions = new SessionContextService();
        var session = sessions.GetOrCreate("user_1", 7);
        session.LastSql = "SELECT 1";
        sessions.Clear("user_1", 7);

        Assert.False(sessions.TrySave(session));
        Assert.Null(sessions.GetOrCreate("user_1", 7).LastSql);
    }
}

public class SchemaRetentionTests
{
    [Fact]
    public async Task SavedSchema_IsReusedWithoutRediscovery()
    {
        await using var fixture = await SchemaFixture.CreateAsync();
        var first = await fixture.Context.GetOrDiscoverAsync("user_1", fixture.Config);
        fixture.Sessions.Clear("user_1", fixture.Config.Id);

        var second = await fixture.Context.GetOrDiscoverAsync("user_1", fixture.Config);

        Assert.False(first.Reused);
        Assert.True(second.Reused);
        Assert.Equal(1, fixture.Schema.DiscoveryCalls);
        Assert.Equal("customers", second.Schema?.Tables.Single().Name);
    }

    [Fact]
    public async Task DeleteConnection_RemovesSavedSchema()
    {
        await using var fixture = await SchemaFixture.CreateAsync();
        await fixture.Context.GetOrDiscoverAsync("user_1", fixture.Config);

        await fixture.Configs.DeleteConfigAsync("user_1", fixture.Config.Id);

        Assert.Null(await fixture.Snapshots.GetAsync("user_1", fixture.Config.Id));
    }

    [Fact]
    public async Task NameOnlyUpdate_KeepsSavedSchema()
    {
        await using var fixture = await SchemaFixture.CreateAsync();
        await fixture.Context.GetOrDiscoverAsync("user_1", fixture.Config);

        await fixture.Configs.UpdateConfigAsync("user_1", new DatabaseConfig
        {
            Id = fixture.Config.Id,
            Name = "Renamed",
            Type = fixture.Config.Type,
            ConnectionString = DatabaseConfigService.MaskedConnectionString
        });

        var kept = await fixture.Snapshots.GetAsync("user_1", fixture.Config.Id);
        Assert.NotNull(kept);
        Assert.Equal("customers", kept!.Tables.Single().Name);
    }

    [Fact]
    public async Task ConnectionChange_RemovesSavedSchema()
    {
        await using var fixture = await SchemaFixture.CreateAsync();
        await fixture.Context.GetOrDiscoverAsync("user_1", fixture.Config);

        await fixture.Configs.UpdateConfigAsync("user_1", new DatabaseConfig
        {
            Id = fixture.Config.Id,
            Name = fixture.Config.Name,
            Type = fixture.Config.Type,
            ConnectionString = "Host=127.0.0.1;Database=other"
        });

        Assert.Null(await fixture.Snapshots.GetAsync("user_1", fixture.Config.Id));
    }

    private sealed class SchemaFixture : IAsyncDisposable
    {
        private readonly AppDbContext _db;

        private SchemaFixture(
            AppDbContext db,
            SessionContextService sessions,
            SchemaSnapshotService snapshots,
            CountingSchemaService schema,
            DatabaseConfigService configs,
            SchemaContextService context,
            DatabaseConfig config)
        {
            _db = db;
            Sessions = sessions;
            Snapshots = snapshots;
            Schema = schema;
            Configs = configs;
            Context = context;
            Config = config;
        }

        public SessionContextService Sessions { get; }
        public SchemaSnapshotService Snapshots { get; }
        public CountingSchemaService Schema { get; }
        public DatabaseConfigService Configs { get; }
        public SchemaContextService Context { get; }
        public DatabaseConfig Config { get; }

        public static async Task<SchemaFixture> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options;
            var db = new AppDbContext(options);
            await db.Database.OpenConnectionAsync();
            await db.Database.EnsureCreatedAsync();

            var sessions = new SessionContextService();
            var snapshots = new SchemaSnapshotService(db, sessions);
            var schema = new CountingSchemaService();
            var configs = new DatabaseConfigService(db, new PlainEncryption(), sessions, schema, snapshots);
            var created = await configs.CreateConfigAsync("user_1", new DatabaseConfig
            {
                Name = "Demo",
                Type = DatabaseType.PostgreSql,
                ConnectionString = "Host=127.0.0.1;Database=datalens_demo"
            });
            var stored = await configs.GetConfigByIdAsync("user_1", created.Id)
                ?? throw new InvalidOperationException("Created connection was not stored.");

            return new SchemaFixture(
                db,
                sessions,
                snapshots,
                schema,
                configs,
                new SchemaContextService(schema, sessions, snapshots),
                stored);
        }

        public async ValueTask DisposeAsync()
        {
            await _db.DisposeAsync();
        }
    }

    private sealed class CountingSchemaService : ISchemaService
    {
        public int DiscoveryCalls { get; private set; }

        public Task<SchemaInfo> GetSchemaInfoAsync(DatabaseConfig config, bool refresh = false)
        {
            DiscoveryCalls++;
            return Task.FromResult(new SchemaInfo
            {
                TotalTableCount = 1,
                Tables = { new TableInfo { Name = "customers", Schema = "public" } }
            });
        }

        public void Invalidate(string userId, int configId)
        {
        }
    }

    private sealed class PlainEncryption : IEncryptionService
    {
        public string Encrypt(string plainText) => plainText;
        public string Decrypt(string cipherText) => cipherText;
    }
}
