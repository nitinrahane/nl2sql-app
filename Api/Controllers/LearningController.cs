using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class LearningController : ControllerBase
{
    private readonly ILearningService _learningService;
    private readonly IDatabaseConfigService _configService;
    private readonly ICurrentUser _currentUser;

    public LearningController(
        ILearningService learningService,
        IDatabaseConfigService configService,
        ICurrentUser currentUser)
    {
        _learningService = learningService;
        _configService = configService;
        _currentUser = currentUser;
    }

    [HttpPost("feedback")]
    public async Task<IActionResult> Feedback([FromBody] LearningFeedbackRequest request)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Table", "KPI", "Bar", "Line", "Area", "Pie", "Scatter", "Heatmap", "3D"
        };
        var chart = string.IsNullOrWhiteSpace(request.ChosenChartType) ? "Table" : request.ChosenChartType.Trim();
        if (!allowed.Contains(chart))
            return BadRequest(new { error = "Unsupported chart type.", errorCode = "invalid_chart" });

        var config = await _configService.GetConfigByIdAsync(_currentUser.UserId, request.DatabaseConfigId);
        if (config == null) return NotFound(new { error = "Database configuration not found" });

        await _learningService.RecordFeedbackAsync(
            _currentUser.UserId,
            request.DatabaseConfigId,
            chart);
        return Ok(new { saved = true });
    }
}
