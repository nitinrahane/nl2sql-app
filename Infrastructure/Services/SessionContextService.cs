using System.Collections.Concurrent;
using Nl2Sql.Core.Interfaces;

namespace Nl2Sql.Infrastructure.Services;

public class SessionContextService : ISessionContextService
{
    private const int MaxSessions = 500;
    private static readonly TimeSpan SessionTtl = TimeSpan.FromHours(12);

    private readonly ConcurrentDictionary<string, SessionContext> _sessions = new();
    private readonly ConcurrentDictionary<string, long> _generations = new();

    public SessionContext GetOrCreate(string userId, int databaseConfigId)
    {
        EvictExpired();
        var key = Key(userId, databaseConfigId);
        var generation = CurrentGeneration(userId, databaseConfigId);
        return _sessions.GetOrAdd(key, _ => new SessionContext
        {
            UserId = userId,
            DatabaseConfigId = databaseConfigId,
            Generation = generation
        });
    }

    public void Save(SessionContext context)
    {
        TrySave(context);
    }

    public bool TrySave(SessionContext context)
    {
        var key = Key(context.UserId, context.DatabaseConfigId);
        if (context.Generation != CurrentGeneration(context.UserId, context.DatabaseConfigId))
        {
            return false;
        }

        context.UpdatedAt = DateTime.UtcNow;
        _sessions[key] = context;
        TrimIfNeeded();
        return true;
    }

    public void Clear(string userId, int databaseConfigId)
    {
        var key = Key(userId, databaseConfigId);
        _generations.AddOrUpdate(key, 1, (_, current) => current + 1);
        _sessions.TryRemove(key, out _);
    }

    public long CurrentGeneration(string userId, int databaseConfigId)
    {
        return _generations.GetOrAdd(Key(userId, databaseConfigId), 0);
    }

    private void EvictExpired()
    {
        var cutoff = DateTime.UtcNow - SessionTtl;
        foreach (var pair in _sessions)
        {
            if (pair.Value.UpdatedAt < cutoff)
            {
                _sessions.TryRemove(pair.Key, out _);
            }
        }
    }

    private void TrimIfNeeded()
    {
        if (_sessions.Count <= MaxSessions) return;
        foreach (var pair in _sessions.OrderBy(p => p.Value.UpdatedAt).Take(_sessions.Count - MaxSessions))
        {
            _sessions.TryRemove(pair.Key, out _);
        }
    }

    private static string Key(string userId, int databaseConfigId) => $"{userId}:{databaseConfigId}";
}
