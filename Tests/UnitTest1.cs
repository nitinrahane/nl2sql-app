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
