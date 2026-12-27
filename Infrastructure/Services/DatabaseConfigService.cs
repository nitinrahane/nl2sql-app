using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class DatabaseConfigService : IDatabaseConfigService
{
    public const string MaskedConnectionString = "********";

    private readonly AppDbContext _context;
    private readonly IEncryptionService _encryptionService;
    private readonly ISessionContextService _sessionService;
    private readonly ISchemaService _schemaService;
    private readonly SchemaSnapshotService _snapshots;

    public DatabaseConfigService(
        AppDbContext context,
        IEncryptionService encryptionService,
        ISessionContextService sessionService,
        ISchemaService schemaService,
        SchemaSnapshotService snapshots)
    {
        _context = context;
        _encryptionService = encryptionService;
        _sessionService = sessionService;
        _schemaService = schemaService;
        _snapshots = snapshots;
    }

    public async Task<IEnumerable<DatabaseConfig>> GetAllConfigsAsync(string userId)
    {
        var configs = await _context.DatabaseConfigs
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderBy(c => c.Name)
            .ToListAsync();

        return configs.Select(ToPublic).ToList();
    }

    public async Task<DatabaseConfig?> GetConfigByIdAsync(string userId, int id)
    {
        var config = await _context.DatabaseConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);
        if (config == null) return null;

        config.ConnectionString = _encryptionService.Decrypt(config.ConnectionString);
        return config;
    }

    public async Task<DatabaseConfig> CreateConfigAsync(string userId, DatabaseConfig config)
    {
        var entity = new DatabaseConfig
        {
            UserId = userId,
            Name = config.Name.Trim(),
            Type = config.Type,
            ConnectionString = _encryptionService.Encrypt(config.ConnectionString),
            CreatedAt = DateTime.UtcNow
        };
        _context.DatabaseConfigs.Add(entity);
        await _context.SaveChangesAsync();
        return ToPublic(entity);
    }

    public async Task UpdateConfigAsync(string userId, DatabaseConfig config)
    {
        var existing = await _context.DatabaseConfigs
            .FirstOrDefaultAsync(c => c.Id == config.Id && c.UserId == userId)
            ?? throw new InvalidOperationException("Database configuration not found");

        var connectionChanged = existing.Type != config.Type;
        existing.Name = config.Name;
        existing.Type = config.Type;
        if (!string.IsNullOrWhiteSpace(config.ConnectionString)
            && !string.Equals(config.ConnectionString, MaskedConnectionString, StringComparison.Ordinal))
        {
            existing.ConnectionString = _encryptionService.Encrypt(config.ConnectionString);
            connectionChanged = true;
        }

        await _context.SaveChangesAsync();

        if (connectionChanged)
        {
            await InvalidateSchemaAsync(userId, config.Id);
        }
    }

    public async Task DeleteConfigAsync(string userId, int id)
    {
        var config = await _context.DatabaseConfigs
            .FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId);
        if (config == null) return;

        var snapshots = _context.SchemaSnapshots.Where(s => s.DatabaseConfigId == id && s.UserId == userId);
        _context.SchemaSnapshots.RemoveRange(snapshots);
        var prefs = _context.LearningPreferences.Where(p => p.DatabaseConfigId == id && p.UserId == userId);
        _context.LearningPreferences.RemoveRange(prefs);
        _context.DatabaseConfigs.Remove(config);
        await _context.SaveChangesAsync();
        await InvalidateSchemaAsync(userId, id);
    }

    private async Task InvalidateSchemaAsync(string userId, int configId)
    {
        _sessionService.Clear(userId, configId);
        _schemaService.Invalidate(userId, configId);
        await _snapshots.DeleteAsync(userId, configId);
    }

    private DatabaseConfig ToPublic(DatabaseConfig config)
    {
        return new DatabaseConfig
        {
            Id = config.Id,
            UserId = config.UserId,
            Name = config.Name,
            Type = config.Type,
            ConnectionString = MaskedConnectionString,
            CreatedAt = config.CreatedAt
        };
    }
}
