using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Nl2Sql.Api.Auth;
using Nl2Sql.Api.Middleware;
using Nl2Sql.Core.Interfaces;
using Nl2Sql.Infrastructure.Data;
using Nl2Sql.Infrastructure.Services;
using Serilog;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/nl2sql-.txt", rollingInterval: RollingInterval.Day)
    .CreateLogger();

builder.Host.UseSerilog();

var clerkAuthority = builder.Configuration["Clerk:Authority"]?.Trim();
var authorizedParties = builder.Configuration.GetSection("Clerk:AuthorizedParties").Get<string[]>()
    ?? Array.Empty<string>();
authorizedParties = authorizedParties.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray();
var clerkConfigured = !string.IsNullOrWhiteSpace(clerkAuthority) && authorizedParties.Length > 0;
var developmentAuthBypass = builder.Environment.IsDevelopment() && !clerkConfigured;

if (!clerkConfigured && !developmentAuthBypass)
{
    throw new InvalidOperationException(
        "Clerk:Authority and Clerk:AuthorizedParties must be configured outside Development.");
}

if (developmentAuthBypass)
{
    Log.Warning("Clerk is not configured. Development authentication bypass is active and every request runs as {UserId}.", DevelopmentAuthenticationHandler.UserId);
}

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddRateLimiting();

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? authorizedParties;
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyMethod()
        .AllowAnyHeader()
        .AllowCredentials());
});

if (developmentAuthBypass)
{
    builder.Services
        .AddAuthentication(DevelopmentAuthenticationHandler.SchemeName)
        .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(
            DevelopmentAuthenticationHandler.SchemeName, _ => { });
}
else
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.Authority = clerkAuthority;
            options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = clerkAuthority!.TrimEnd('/'),
                ValidateAudience = false,
                ValidateLifetime = true,
                NameClaimType = ClaimTypes.NameIdentifier,
                ClockSkew = TimeSpan.FromMinutes(1)
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var azp = context.Principal?.FindFirstValue("azp");
                    if (string.IsNullOrEmpty(azp) || !authorizedParties.Contains(azp, StringComparer.OrdinalIgnoreCase))
                    {
                        context.Fail("The authorized party claim is missing or not allowed.");
                    }
                    return Task.CompletedTask;
                }
            };
        });
}

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IDatabaseConnectionFactory, Nl2Sql.Infrastructure.Database.DatabaseConnectionFactory>();
builder.Services.AddScoped<IEncryptionService, EncryptionService>();
builder.Services.AddScoped<IDatabaseConfigService, DatabaseConfigService>();
builder.Services.AddScoped<ISchemaService, SchemaService>();
builder.Services.AddScoped<ISqlValidationService, SqlValidationService>();
builder.Services.AddScoped<IQueryExecutionService, QueryExecutionService>();
builder.Services.AddSingleton<ISessionContextService, SessionContextService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IBudgetService, BudgetService>();
builder.Services.AddScoped<ILearningService, LearningService>();
builder.Services.AddScoped<SchemaSnapshotService>();
builder.Services.AddScoped<SchemaContextService>();
builder.Services.AddHttpClient<IAIService, ClaudeApiService>();
builder.Services.AddHttpClient<IAgentService, AgentOrchestrator>();

var appDb = builder.Configuration.GetConnectionString("AppDb") ?? "Data Source=datalens.db";
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(appDb));

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    EnsureBudgetLedgerSchema(db);
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<CorrelationIdMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors("AllowReactApp");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program
{
    private static void EnsureBudgetLedgerSchema(AppDbContext db)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            connection.Open();
        }

        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(BudgetLedgers)";
        var hasReservedTokens = false;
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                if (string.Equals(reader["name"]?.ToString(), "ReservedTokens", StringComparison.OrdinalIgnoreCase))
                {
                    hasReservedTokens = true;
                    break;
                }
            }
        }

        if (!hasReservedTokens)
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE BudgetLedgers ADD COLUMN ReservedTokens INTEGER NOT NULL DEFAULT 0");
        }
    }
}
