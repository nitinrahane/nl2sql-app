using Microsoft.EntityFrameworkCore;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Infrastructure.Data;

namespace Nl2Sql.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly AppDbContext _context;

    public AuditService(AppDbContext context)
    {
        _context = context;
    }

    public async Task WriteAsync(AuditEvent auditEvent)
    {
        auditEvent.CreatedAt = DateTime.UtcNow;
        _context.AuditEvents.Add(auditEvent);
        await _context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<AuditEvent>> ListAsync(string userId, int limit = 50)
    {
        return await _context.AuditEvents
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(limit)
            .ToListAsync();
    }
}
