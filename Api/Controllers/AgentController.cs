using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class AgentController : ControllerBase
{
    private readonly IAgentService _agentService;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<AgentController> _logger;

    public AgentController(IAgentService agentService, ICurrentUser currentUser, ILogger<AgentController> logger)
    {
        _agentService = agentService;
        _currentUser = currentUser;
        _logger = logger;
    }

    [HttpPost("ask")]
    public async Task<ActionResult<AgentResponse>> Ask([FromBody] AgentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            return BadRequest(new { error = "Question is required", errorCode = "invalid_question" });
        if (request.Question.Length > 2000)
            return BadRequest(new { error = "Question must be 2000 characters or fewer.", errorCode = "invalid_question" });
        if (request.DatabaseConfigId <= 0)
            return BadRequest(new { error = "databaseConfigId is required.", errorCode = "invalid_config" });

        _logger.LogInformation("Agent request for user {UserId} db {DbId}", _currentUser.UserId, request.DatabaseConfigId);

        var response = await _agentService.AskAsync(_currentUser.UserId, request.Question, request.DatabaseConfigId);
        if (response.ErrorCode == "budget_exhausted")
            return StatusCode(StatusCodes.Status429TooManyRequests, response);

        return Ok(response);
    }
}
