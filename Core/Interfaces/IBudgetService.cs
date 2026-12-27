using Nl2Sql.Core.Models;

namespace Nl2Sql.Core.Interfaces;

public interface IBudgetService
{
    Task<BudgetStatus> GetStatusAsync(string userId);
    Task<bool> HasCapacityAsync(string userId);
    Task RecordAsync(string userId, int inputTokens, int outputTokens);
    Task<BudgetReservation> TryReserveAsync(string userId, int requestedTokens);
    Task SettleAsync(string userId, int reservedTokens, int inputTokens, int outputTokens);
}
