namespace Nl2Sql.Core.Entities;

public class LearningPreference
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int DatabaseConfigId { get; set; }
    public string PreferredChartType { get; set; } = "Table";
    public int FeedbackCount { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
