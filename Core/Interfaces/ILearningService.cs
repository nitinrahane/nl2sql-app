namespace Nl2Sql.Core.Interfaces;

public interface ILearningService
{
    Task<string?> GetPreferredChartAsync(string userId, int databaseConfigId);
    Task RecordFeedbackAsync(string userId, int databaseConfigId, string chosenChartType);
}
