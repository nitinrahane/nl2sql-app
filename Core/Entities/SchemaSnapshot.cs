namespace Nl2Sql.Core.Entities;

public class SchemaSnapshot
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int DatabaseConfigId { get; set; }
    public string SchemaJson { get; set; } = "{}";
    public int Version { get; set; } = 1;
    public DateTime DiscoveredAt { get; set; } = DateTime.UtcNow;
}
