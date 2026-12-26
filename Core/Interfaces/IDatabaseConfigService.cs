using Nl2Sql.Core.Entities;

namespace Nl2Sql.Core.Interfaces;

public interface IDatabaseConfigService
{
    Task<IEnumerable<DatabaseConfig>> GetAllConfigsAsync(string userId);
    Task<DatabaseConfig?> GetConfigByIdAsync(string userId, int id);
    Task<DatabaseConfig> CreateConfigAsync(string userId, DatabaseConfig config);
    Task UpdateConfigAsync(string userId, DatabaseConfig config);
    Task DeleteConfigAsync(string userId, int id);
}
