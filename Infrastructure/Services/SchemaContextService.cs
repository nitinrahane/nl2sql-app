using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Infrastructure.Services;

public sealed class SchemaContextLoad
{
    public SchemaInfo? Schema { get; init; }
    public bool Reused { get; init; }
    public bool Conflict { get; init; }
}

public class SchemaContextService
{
    private readonly ISchemaService _schemaService;
    private readonly ISessionContextService _sessionService;
    private readonly SchemaSnapshotService _snapshots;

    public SchemaContextService(
        ISchemaService schemaService,
        ISessionContextService sessionService,
        SchemaSnapshotService snapshots)
    {
        _schemaService = schemaService;
        _sessionService = sessionService;
        _snapshots = snapshots;
    }

    public async Task<SchemaContextLoad> GetOrDiscoverAsync(string userId, DatabaseConfig config)
    {
        var generation = _sessionService.CurrentGeneration(userId, config.Id);
        var session = _sessionService.GetOrCreate(userId, config.Id);
        if (session.Schema != null && session.Generation == generation)
        {
            return new SchemaContextLoad { Schema = session.Schema, Reused = true };
        }

        var snapshot = await _snapshots.GetAsync(userId, config.Id);
        var reused = snapshot != null;
        var schema = snapshot ?? await _schemaService.GetSchemaInfoAsync(config);

        if (_sessionService.CurrentGeneration(userId, config.Id) != generation)
        {
            return new SchemaContextLoad { Conflict = true };
        }

        if (!reused)
        {
            var saved = await _snapshots.SaveAsync(userId, config.Id, schema, generation);
            if (!saved)
            {
                return new SchemaContextLoad { Conflict = true };
            }
        }

        session.Schema = schema;
        session.Generation = generation;
        if (!_sessionService.TrySave(session))
        {
            return new SchemaContextLoad { Conflict = true };
        }

        return new SchemaContextLoad { Schema = schema, Reused = reused };
    }
}
