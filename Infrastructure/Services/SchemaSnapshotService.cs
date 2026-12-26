using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class SchemaSnapshotService
{
    private readonly AppDbContext _context;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public SchemaSnapshotService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<SchemaInfo?> GetAsync(string userId, int databaseConfigId)
    {
        var snapshot = await _context.SchemaSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);
        if (snapshot == null) return null;
        return JsonSerializer.Deserialize<SchemaInfo>(snapshot.SchemaJson, JsonOptions);
    }

    public async Task SaveAsync(string userId, int databaseConfigId, SchemaInfo schema)
    {
        var snapshot = await _context.SchemaSnapshots
            .FirstOrDefaultAsync(s => s.UserId == userId && s.DatabaseConfigId == databaseConfigId);

        var json = JsonSerializer.Serialize(schema, JsonOptions);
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

        await _context.SaveChangesAsync();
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
