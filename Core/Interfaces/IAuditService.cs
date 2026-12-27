using Nl2Sql.Core.Entities;

namespace Nl2Sql.Core.Interfaces;

public interface IAuditService
{
    Task WriteAsync(AuditEvent auditEvent);
    Task<IReadOnlyList<AuditEvent>> ListAsync(string userId, int limit = 50);
}
