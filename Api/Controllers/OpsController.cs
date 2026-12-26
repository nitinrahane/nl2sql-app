using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class OpsController : ControllerBase
{
    private readonly IBudgetService _budgetService;
    private readonly IAuditService _auditService;
    private readonly ICurrentUser _currentUser;

    public OpsController(IBudgetService budgetService, IAuditService auditService, ICurrentUser currentUser)
    {
        _budgetService = budgetService;
        _auditService = auditService;
        _currentUser = currentUser;
    }

    [HttpGet("budget")]
    public async Task<IActionResult> Budget()
    {
        return Ok(await _budgetService.GetStatusAsync(_currentUser.UserId));
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] int limit = 50)
    {
        limit = Math.Clamp(limit, 1, 100);
        return Ok(await _auditService.ListAsync(_currentUser.UserId, limit));
    }
}
