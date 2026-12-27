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
    private readonly IDatabaseConfigService _configService;
    private readonly SchemaContextService _schemaContext;
    private readonly ICurrentUser _currentUser;

    public SchemaController(
        IDatabaseConfigService configService,
        SchemaContextService schemaContext,
        ICurrentUser currentUser)
    {
        _configService = configService;
        _schemaContext = schemaContext;
        _currentUser = currentUser;
    }

    [HttpGet("{configId}")]
    public async Task<ActionResult<SchemaInfo>> GetSchema(int configId)
    {
        var config = await _configService.GetConfigByIdAsync(_currentUser.UserId, configId);
        if (config == null) return NotFound(new { error = "Database configuration not found" });

        try
        {
            var loaded = await _schemaContext.GetOrDiscoverAsync(_currentUser.UserId, config);
            if (loaded.Conflict)
            {
                return Conflict(new { error = "Schema context changed. Retry the request.", errorCode = "schema_changed" });
            }

            return Ok(loaded.Schema);
        }
        catch (Exception)
        {
            return StatusCode(500, new { error = "Could not retrieve schema.", errorCode = "schema_error" });
        }
    }
}
