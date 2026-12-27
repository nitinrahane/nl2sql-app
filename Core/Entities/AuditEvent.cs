namespace Nl2Sql.Core.Entities;

public class AuditEvent
{
    public long Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int? DatabaseConfigId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public string? SqlFingerprint { get; set; }
    public int RowCount { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public int RetryCount { get; set; }
    public long DurationMs { get; set; }
    public string? ErrorCode { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
