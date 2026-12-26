using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Nl2Sql.Core.Entities;
using Nl2Sql.Core.Enums;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Core.Models;

namespace Nl2Sql.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class DatabaseConfigController : ControllerBase
{
    private readonly IDatabaseConfigService _service;
    private readonly IDatabaseConnectionFactory _connectionFactory;
    private readonly ICurrentUser _currentUser;

    public DatabaseConfigController(
        IDatabaseConfigService service,
        IDatabaseConnectionFactory connectionFactory,
        ICurrentUser currentUser)
    {
        _service = service;
        _connectionFactory = connectionFactory;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<DatabaseConfig>>> GetAll()
    {
        return Ok(await _service.GetAllConfigsAsync(_currentUser.UserId));
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<DatabaseConfig>> GetById(int id)
    {
        var config = await _service.GetConfigByIdAsync(_currentUser.UserId, id);
        if (config == null) return NotFound();
        config.ConnectionString = "********";
        return Ok(config);
    }

    [HttpPost]
    public async Task<ActionResult<DatabaseConfig>> Create(DatabaseConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.Name))
            return BadRequest(new { error = "Name is required" });
        if (string.IsNullOrWhiteSpace(config.ConnectionString))
            return BadRequest(new { error = "Connection string is required" });

        var createdConfig = await _service.CreateConfigAsync(_currentUser.UserId, config);
        return CreatedAtAction(nameof(GetById), new { id = createdConfig.Id }, createdConfig);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, DatabaseConfig config)
    {
        if (id != config.Id) return BadRequest();
        try
        {
            await _service.UpdateConfigAsync(_currentUser.UserId, config);
            return NoContent();
        }
        catch (InvalidOperationException)
        {
            return NotFound();
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteConfigAsync(_currentUser.UserId, id);
        return NoContent();
    }

    [HttpPost("test")]
    public async Task<ActionResult<TestConnectionResponse>> TestConnection([FromBody] TestConnectionRequest request)
    {
        return Ok(await ProbeAsync((DatabaseType)request.Type, request.ConnectionString));
    }

    [HttpPost("{id}/test")]
    public async Task<ActionResult<TestConnectionResponse>> TestExistingConnection(int id)
    {
        var config = await _service.GetConfigByIdAsync(_currentUser.UserId, id);
        if (config == null) return NotFound(new { error = "Database configuration not found" });

        return Ok(await ProbeAsync(config.Type, config.ConnectionString));
    }

    private async Task<TestConnectionResponse> ProbeAsync(DatabaseType dbType, string connectionString)
    {
        try
        {
            using var connection = _connectionFactory.CreateConnection(dbType, connectionString);
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await Task.Run(() => connection.Open());
            }

            var tableCountQuery = dbType switch
            {
                DatabaseType.SqlServer => "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'",
                DatabaseType.PostgreSql => "SELECT COUNT(*) FROM information_schema.tables WHERE table_type = 'BASE TABLE' AND table_schema NOT IN ('information_schema', 'pg_catalog')",
                DatabaseType.MySql => "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_SCHEMA = DATABASE()",
                _ => throw new ArgumentException("Unsupported database type")
            };

            using var cmd = connection.CreateCommand();
            cmd.CommandText = tableCountQuery;
            cmd.CommandTimeout = 10;
            var tableCount = Convert.ToInt32(await Task.Run(() => cmd.ExecuteScalar()));

            return new TestConnectionResponse
            {
                Success = true,
                Message = $"Connected successfully. Found {tableCount} table(s).",
                TableCount = tableCount
            };
        }
        catch
        {
            return new TestConnectionResponse
            {
                Success = false,
                Message = "Connection failed. Check the database type, host, and credentials."
            };
        }
    }
}
