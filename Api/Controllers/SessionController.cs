using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Services;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class SessionController : ControllerBase
{
    private readonly ISessionContextService _sessionService;
    private readonly ISchemaService _schemaService;
    private readonly SchemaSnapshotService _snapshots;
    private readonly IDatabaseConfigService _configService;
    private readonly ICurrentUser _currentUser;

    public SessionController(
        ISessionContextService sessionService,
        ISchemaService schemaService,
        SchemaSnapshotService snapshots,
        IDatabaseConfigService configService,
        ICurrentUser currentUser)
    {
        _sessionService = sessionService;
        _schemaService = schemaService;
        _snapshots = snapshots;
        _configService = configService;
        _currentUser = currentUser;
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] SessionRefreshRequest request)
    {
        var userId = _currentUser.UserId;
        var config = await _configService.GetConfigByIdAsync(userId, request.DatabaseConfigId);
        if (config == null) return NotFound(new { error = "Database configuration not found" });

        _sessionService.Clear(userId, request.DatabaseConfigId);
        _schemaService.Invalidate(userId, request.DatabaseConfigId);
        await _snapshots.DeleteAsync(userId, request.DatabaseConfigId);
        _sessionService.Clear(userId, request.DatabaseConfigId);
        return Ok(new { cleared = true });
    }
}
