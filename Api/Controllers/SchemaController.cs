using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Services;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class SchemaController : ControllerBase
{
    private readonly ISchemaService _schemaService;
    private readonly IDatabaseConfigService _configService;
    private readonly ISessionContextService _sessionService;
    private readonly SchemaSnapshotService _snapshots;
    private readonly ICurrentUser _currentUser;

    public SchemaController(
        ISchemaService schemaService,
        IDatabaseConfigService configService,
        ISessionContextService sessionService,
        SchemaSnapshotService snapshots,
        ICurrentUser currentUser)
    {
        _schemaService = schemaService;
        _configService = configService;
        _sessionService = sessionService;
        _snapshots = snapshots;
        _currentUser = currentUser;
    }

    [HttpGet("{configId}")]
    public async Task<ActionResult<SchemaInfo>> GetSchema(int configId, [FromQuery] bool refresh = false)
    {
        var config = await _configService.GetConfigByIdAsync(_currentUser.UserId, configId);
        if (config == null) return NotFound(new { error = "Database configuration not found" });

        try
        {
            var userId = _currentUser.UserId;
            var generation = _sessionService.CurrentGeneration(userId, configId);
            var session = _sessionService.GetOrCreate(userId, configId);
            if (!refresh && session.Schema != null && session.Generation == generation) return Ok(session.Schema);

            SchemaInfo schema;
            if (!refresh)
            {
                schema = await _snapshots.GetAsync(userId, configId)
                    ?? await _schemaService.GetSchemaInfoAsync(config);
            }
            else
            {
                schema = await _schemaService.GetSchemaInfoAsync(config, refresh: true);
            }

            if (_sessionService.CurrentGeneration(userId, configId) != generation)
            {
                return Conflict(new { error = "Schema context was refreshed. Retry the request.", errorCode = "schema_refreshed" });
            }

            var saved = await _snapshots.SaveAsync(userId, configId, schema, generation);
            if (!saved)
            {
                return Conflict(new { error = "Schema context was refreshed. Retry the request.", errorCode = "schema_refreshed" });
            }

            session.Schema = schema;
            session.Generation = generation;
            if (!_sessionService.TrySave(session))
            {
                return Conflict(new { error = "Schema context was refreshed. Retry the request.", errorCode = "schema_refreshed" });
            }
            return Ok(schema);
        }
        catch (Exception)
        {
            return StatusCode(500, new { error = "Could not retrieve schema.", errorCode = "schema_error" });
        }
    }
}
