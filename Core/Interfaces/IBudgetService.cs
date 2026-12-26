using Nl2Sql.Core.Models;

namespace Nl2Sql.Core.Interfaces;

public interface IBudgetService
{
    Task<BudgetStatus> GetStatusAsync(string userId);
    Task<bool> HasCapacityAsync(string userId);
    Task RecordAsync(string userId, int inputTokens, int outputTokens);
}
