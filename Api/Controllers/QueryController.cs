using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;
using Nl2Sql.Infrastructure.Services;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class QueryController : ControllerBase
{
    private readonly IAIService _aiService;
    private readonly SchemaContextService _schemaContext;
    private readonly IDatabaseConfigService _configService;
    private readonly ISqlValidationService _validationService;
    private readonly IQueryExecutionService _executionService;
    private readonly ICurrentUser _currentUser;
    private readonly IBudgetService _budgetService;
    private readonly ILogger<QueryController> _logger;

    public QueryController(
        IAIService aiService,
        SchemaContextService schemaContext,
        IDatabaseConfigService configService,
        ISqlValidationService validationService,
        IQueryExecutionService executionService,
        ICurrentUser currentUser,
        IBudgetService budgetService,
        ILogger<QueryController> logger)
    {
        _aiService = aiService;
        _schemaContext = schemaContext;
        _configService = configService;
        _validationService = validationService;
        _executionService = executionService;
        _currentUser = currentUser;
        _budgetService = budgetService;
        _logger = logger;
    }

    [HttpPost("suggest")]
    public async Task<ActionResult<List<string>>> SuggestQuestions([FromBody] AiQueryRequest request)
    {
        var userId = _currentUser.UserId;
        var config = await _configService.GetConfigByIdAsync(userId, request.DatabaseConfigId);
        if (config == null)
            return NotFound(new { error = "Database configuration not found" });

        if (!await _budgetService.HasCapacityAsync(userId))
            return StatusCode(429, new { error = "Daily token budget is exhausted.", errorCode = "budget_exhausted" });

        var loaded = await _schemaContext.GetOrDiscoverAsync(userId, config);
        if (loaded.Conflict || loaded.Schema == null)
            return Conflict(new { error = "Schema context changed. Retry the request.", errorCode = "schema_changed" });

        var overview = new SchemaPromptService().FormatOverview(loaded.Schema);
        var estimatedTokens = Math.Max(2048, overview.Length / 3 + 512);
        var status = await _budgetService.GetStatusAsync(userId);
        if (status.RemainingToday < estimatedTokens)
            return StatusCode(429, new { error = "Daily token budget is exhausted.", errorCode = "budget_exhausted" });

        var reservation = await _budgetService.TryReserveAsync(userId, estimatedTokens);
        if (!reservation.Accepted)
            return StatusCode(429, new { error = "Daily token budget is exhausted.", errorCode = "budget_exhausted" });

        try
        {
            var result = await _aiService.GenerateSuggestionsAsync(loaded.Schema, config.Type);
            await _budgetService.SettleAsync(userId, reservation.ReservedTokens, result.InputTokens, result.OutputTokens);
            return Ok(result.Suggestions);
        }
        catch (AnthropicResponseException ex)
        {
            await _budgetService.SettleAsync(userId, reservation.ReservedTokens, ex.InputTokens, ex.OutputTokens);
            _logger.LogError(ex, "Error generating suggestions");
            return StatusCode(500, new { error = "Failed to generate suggestions.", errorCode = "suggest_failed" });
        }
        catch (Exception ex)
        {
            await _budgetService.SettleAsync(userId, reservation.ReservedTokens, 0, 0);
            _logger.LogError(ex, "Error generating suggestions");
            return StatusCode(500, new { error = "Failed to generate suggestions.", errorCode = "suggest_failed" });
        }
    }

    [HttpPost("execute")]
    public async Task<ActionResult<QueryResult>> ExecuteQuery([FromBody] ExecuteQueryRequest request)
    {
        var config = await _configService.GetConfigByIdAsync(_currentUser.UserId, request.DatabaseConfigId);
        if (config == null)
            return NotFound(new { error = "Database configuration not found" });

        if (!_validationService.ValidateQuery(request.SqlQuery, config.Type, out var validationError))
            return BadRequest(new { error = $"Query validation failed: {validationError}", errorCode = "sql_blocked" });

        try
        {
            var result = await _executionService.ExecuteQueryAsync(request.SqlQuery, config);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error executing query");
            return StatusCode(500, new { error = "Failed to execute query.", errorCode = "execute_failed" });
        }
    }
}
