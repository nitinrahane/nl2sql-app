using Nl2Sql.Core.Models;

namespace Nl2Sql.Core.Interfaces;

public class SessionContext
{
    public string UserId { get; set; } = string.Empty;
    public int DatabaseConfigId { get; set; }
    public SchemaInfo? Schema { get; set; }
    public string? LastSql { get; set; }
    public string? LastResultSummary { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public long Generation { get; set; }
}

public interface ISessionContextService
{
    SessionContext GetOrCreate(string userId, int databaseConfigId);
    void Save(SessionContext context);
    bool TrySave(SessionContext context);
    void Clear(string userId, int databaseConfigId);
    long CurrentGeneration(string userId, int databaseConfigId);
}
