using System.Collections.Concurrent;
using Nl2Sql.Core.Interfaces;

namespace Nl2Sql.Infrastructure.Services;

public class SessionContextService : ISessionContextService
{
    private readonly ConcurrentDictionary<string, SessionContext> _sessions = new();

    public SessionContext GetOrCreate(string userId, int databaseConfigId)
    {
        return _sessions.GetOrAdd(Key(userId, databaseConfigId), _ => new SessionContext
        {
            UserId = userId,
            DatabaseConfigId = databaseConfigId
        });
    }

    public void Save(SessionContext context)
    {
        context.UpdatedAt = DateTime.UtcNow;
        _sessions[Key(context.UserId, context.DatabaseConfigId)] = context;
    }

    public void Clear(string userId, int databaseConfigId)
    {
        _sessions.TryRemove(Key(userId, databaseConfigId), out _);
    }

    private static string Key(string userId, int databaseConfigId) => $"{userId}:{databaseConfigId}";
}
