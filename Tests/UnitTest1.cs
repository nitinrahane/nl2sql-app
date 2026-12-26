using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nl2Sql.Core.Enums;
using Nl2Sql.Infrastructure.Data;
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
}
