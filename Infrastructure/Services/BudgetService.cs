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
        var ledger = await GetLedgerAsync(userId);
        var used = ledger == null ? 0 : ledger.InputTokens + ledger.OutputTokens;
        var reserved = ledger?.ReservedTokens ?? 0;
        return new BudgetStatus
        {
            DailyLimit = _dailyLimit,
            UsedToday = used,
            ReservedToday = reserved,
            RemainingToday = Math.Max(0, _dailyLimit - used - reserved)
        };
    }

    public async Task<bool> HasCapacityAsync(string userId)
    {
        var status = await GetStatusAsync(userId);
        return status.RemainingToday > 0;
    }

    public async Task RecordAsync(string userId, int inputTokens, int outputTokens)
    {
        await SettleAsync(userId, 0, inputTokens, outputTokens);
    }

    public async Task<BudgetReservation> TryReserveAsync(string userId, int requestedTokens)
    {
        requestedTokens = Math.Max(1, requestedTokens);
        await EnsureLedgerAsync(userId);
        var day = Today();

        var updated = await _context.BudgetLedgers
            .Where(b => b.UserId == userId && b.Day == day
                && b.InputTokens + b.OutputTokens + b.ReservedTokens + requestedTokens <= _dailyLimit)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(b => b.ReservedTokens, b => b.ReservedTokens + requestedTokens));

        return new BudgetReservation
        {
            Accepted = updated == 1,
            ReservedTokens = updated == 1 ? requestedTokens : 0
        };
    }

    public async Task SettleAsync(string userId, int reservedTokens, int inputTokens, int outputTokens)
    {
        reservedTokens = Math.Max(0, reservedTokens);
        inputTokens = Math.Max(0, inputTokens);
        outputTokens = Math.Max(0, outputTokens);
        await EnsureLedgerAsync(userId);
        var day = Today();
        var counted = inputTokens + outputTokens > 0 ? 1 : 0;

        await _context.BudgetLedgers
            .Where(b => b.UserId == userId && b.Day == day)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(b => b.ReservedTokens, b => b.ReservedTokens > reservedTokens ? b.ReservedTokens - reservedTokens : 0)
                .SetProperty(b => b.InputTokens, b => b.InputTokens + inputTokens)
                .SetProperty(b => b.OutputTokens, b => b.OutputTokens + outputTokens)
                .SetProperty(b => b.RequestCount, b => b.RequestCount + counted));
    }

    private async Task EnsureLedgerAsync(string userId)
    {
        var day = Today();
        if (await _context.BudgetLedgers.AnyAsync(b => b.UserId == userId && b.Day == day))
        {
            return;
        }

        _context.BudgetLedgers.Add(new BudgetLedger
        {
            UserId = userId,
            Day = day
        });

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
        }
    }

    private async Task<BudgetLedger?> GetLedgerAsync(string userId)
    {
        var day = Today();
        return await _context.BudgetLedgers
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.UserId == userId && b.Day == day);
    }

    private static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow);
}
