using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class BudgetService : IBudgetService
{
    private readonly AppDbContext _context;
    private readonly int _dailyLimit;

    public BudgetService(AppDbContext context, IConfiguration configuration)
    {
        _context = context;
        _dailyLimit = int.TryParse(configuration["Budget:DailyTokenLimit"], out var configured) && configured > 0
            ? configured
            : 200_000;
    }

    public async Task<BudgetStatus> GetStatusAsync(string userId)
    {
        var used = await GetUsedAsync(userId);
        return new BudgetStatus
        {
            DailyLimit = _dailyLimit,
            UsedToday = used,
            RemainingToday = Math.Max(0, _dailyLimit - used)
        };
    }

    public async Task<bool> HasCapacityAsync(string userId)
    {
        var status = await GetStatusAsync(userId);
        return status.RemainingToday > 0;
    }

    public async Task RecordAsync(string userId, int inputTokens, int outputTokens)
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var ledger = await _context.BudgetLedgers
            .FirstOrDefaultAsync(b => b.UserId == userId && b.Day == day);

        if (ledger == null)
        {
            ledger = new BudgetLedger { UserId = userId, Day = day };
            _context.BudgetLedgers.Add(ledger);
        }

        ledger.InputTokens += Math.Max(0, inputTokens);
        ledger.OutputTokens += Math.Max(0, outputTokens);
        ledger.RequestCount += 1;
        await _context.SaveChangesAsync();
    }

    private async Task<int> GetUsedAsync(string userId)
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        var ledger = await _context.BudgetLedgers
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.UserId == userId && b.Day == day);
        return ledger == null ? 0 : ledger.InputTokens + ledger.OutputTokens;
    }
}
