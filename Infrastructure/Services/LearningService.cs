using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class LearningService : ILearningService
{
    private readonly AppDbContext _context;

    public LearningService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<string?> GetPreferredChartAsync(string userId, int databaseConfigId)
    {
        var pref = await _context.LearningPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId && p.DatabaseConfigId == databaseConfigId);
        return pref?.PreferredChartType;
    }

    public async Task RecordFeedbackAsync(string userId, int databaseConfigId, string chosenChartType)
    {
        var chart = string.IsNullOrWhiteSpace(chosenChartType) ? "Table" : chosenChartType.Trim();
        var pref = await _context.LearningPreferences
            .FirstOrDefaultAsync(p => p.UserId == userId && p.DatabaseConfigId == databaseConfigId);

        if (pref == null)
        {
            pref = new LearningPreference
            {
                UserId = userId,
                DatabaseConfigId = databaseConfigId,
                PreferredChartType = chart,
                FeedbackCount = 1,
                UpdatedAt = DateTime.UtcNow
            };
            _context.LearningPreferences.Add(pref);
            try
            {
                await _context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException)
            {
                _context.ChangeTracker.Clear();
                pref = await _context.LearningPreferences
                    .FirstAsync(p => p.UserId == userId && p.DatabaseConfigId == databaseConfigId);
            }
        }

        pref.PreferredChartType = chart;
        pref.FeedbackCount += 1;
        pref.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();
    }
}
