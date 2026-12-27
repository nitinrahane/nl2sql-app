using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class SchemaSnapshotService
{
    private readonly AppDbContext _context;
    private readonly ISessionContextService _sessionService;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public SchemaSnapshotService(AppDbContext context, ISessionContextService sessionService)
    {
        _context = context;
        _sessionService = sessionService;
    }

    public async Task<SchemaInfo?> GetAsync(string userId, int databaseConfigId)
    {
        var snapshot = await _context.SchemaSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);
        if (snapshot == null) return null;
        return JsonSerializer.Deserialize<SchemaInfo>(snapshot.SchemaJson, JsonOptions);
    }

    public async Task<bool> SaveAsync(string userId, int databaseConfigId, SchemaInfo schema, long expectedGeneration)
    {
        if (_sessionService.CurrentGeneration(userId, databaseConfigId) != expectedGeneration)
        {
            return false;
        }

        var json = JsonSerializer.Serialize(schema, JsonOptions);
        var snapshot = await _context.SchemaSnapshots
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);

        if (snapshot == null)
        {
            _context.SchemaSnapshots.Add(new SchemaSnapshot
            {
                UserId = userId,
                DatabaseConfigId = databaseConfigId,
                SchemaJson = json,
                Version = 1,
                DiscoveredAt = DateTime.UtcNow
            });
        }
        else
        {
            snapshot.SchemaJson = json;
            snapshot.Version += 1;
            snapshot.DiscoveredAt = DateTime.UtcNow;
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            if (_sessionService.CurrentGeneration(userId, databaseConfigId) != expectedGeneration)
            {
                return false;
            }

            var existing = await _context.SchemaSnapshots
                .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);
            if (existing == null) throw;
            existing.SchemaJson = json;
            existing.Version += 1;
            existing.DiscoveredAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        if (_sessionService.CurrentGeneration(userId, databaseConfigId) != expectedGeneration)
        {
            await DeleteAsync(userId, databaseConfigId);
            return false;
        }

        return true;
    }

    public async Task DeleteAsync(string userId, int databaseConfigId)
    {
        var snapshot = await _context.SchemaSnapshots
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);
        if (snapshot == null) return;
        _context.SchemaSnapshots.Remove(snapshot);
        await _context.SaveChangesAsync();
    }
}
