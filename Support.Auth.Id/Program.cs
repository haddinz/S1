using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using Hangfire;
using Hangfire.Dashboard.BasicAuthorization;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Support.Auth.Id;
using Support.Auth.Id.Domain.ValueObject;
using Support.Auth.Id.Middleware;
using Support.Auth.Id.Models.Enum;
using Support.Auth.Id.Services.HealthChecks;
using Support.Auth.Id.Repository;
using Support.Auth.Id.Repository.Data;
using Support.Notification.Id;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Add Connection InMemory Database
// Console.WriteLine("--> Using InMemory Database");
// builder.Services.AddDbContext<AppDbContext>(opt => opt.UseInMemoryDatabase("AuthMemory"));

// Add Connection PostgresSQL Database
Console.WriteLine("--> Support Auth Using PostgresSql Database");
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseNpgsql(builder.Configuration.GetConnectionString("PostgresConn"))
);

// Add Connection Hangfire PostgresSQL Database
builder.Services.AddHangfire(config => config.UsePostgreSqlStorage(
    c => c.UseNpgsqlConnection(builder.Configuration.GetConnectionString("PostgresConn"))
));

// Add Option a substitute from Configuration
builder
    .Services.AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection(JwtSettings.SectionName))
    .ValidateOnStart();
builder
    .Services.AddOptions<FrontendSettings>()
    .Bind(builder.Configuration.GetSection(FrontendSettings.SectionName))
    .ValidateOnStart();

builder 
    .Services.AddOptions<HangfireDashboard>()
    .Bind(builder.Configuration.GetSection(HangfireDashboard.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder
    .Services.AddOptions<RedisSettings>()
    .Bind(builder.Configuration.GetSection(RedisSettings.SectionName))
    .Validate(
        settings => !string.IsNullOrWhiteSpace(settings.ConnectionString),
        "Redis ConnectionString must be configured."
    )
    .Validate(
        settings => settings.ConnectTimeoutMs > 0,
        "Redis ConnectTimeoutMs must be greater than zero."
    )
    .Validate(
        settings => settings.SyncTimeoutMs > 0,
        "Redis SyncTimeoutMs must be greater than zero."
    )
    .ValidateOnStart();

ProxySettings proxySettings =
    builder.Configuration.GetSection(ProxySettings.SectionName).Get<ProxySettings>()
    ?? new ProxySettings();

builder.Services.Configure<ForwardedHeadersOptions>(opt =>
{
    opt.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opt.ForwardLimit = proxySettings.ForwardLimit;

    foreach(string proxy in proxySettings.KnownProxies)
    {
        opt.KnownProxies.Add(IPAddress.Parse(proxy));
    }

    foreach(string network in proxySettings.KnownNetworks)
    {
        string[] parts = network.Split('/');
        opt.KnownIPNetworks.Add
        (
            new System.Net.IPNetwork(IPAddress.Parse(parts[0]), int.Parse(parts[1]))
        );
    }
});

// Add disable ModelState Behaviour
// builder.Services.Configure<ApiBehaviorOptions>(opt => opt.SuppressModelStateInvalidFilter = true);


JwtSettings jwtSettings =
    builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? throw new InvalidOperationException("JwtSettings configuration missing.");

builder
    .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,

            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtSettings.SecurityKey)
            ),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = JwtRegisteredClaimNames.Email,

            ClockSkew = TimeSpan.FromSeconds(jwtSettings.ClockSkewSeconds),
        };
    });

builder
    .Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", policy => policy.RequireRole(RoleEnum.Admin.ToString()))
    .AddPolicy(
        "User",
        policy => policy.RequireRole(RoleEnum.Admin.ToString(), RoleEnum.User.ToString())
    );

// Depedenci Injection Auth (DI)
builder.Services.AddAuthModule(builder.Configuration);
builder.Services.AddNotificationModule(builder.Configuration);

// Infrastructure health: only Redis is registered here; no database probe.
builder.Services.AddHealthChecks()
    .AddCheck<RedisHealthCheck>("redis", tags: new[] { "infra", "redis" });

// Add Hangfire and Background Worker
// builder.Services.AddHostedService<OutboxWorkerService>();
var workerCount = builder.Configuration.GetValue<int?>("Hangfire:WorkerCount") ?? (builder.Environment.IsProduction() ? 5 : 1);
builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = workerCount;
    options.Queues = new[] { "email", "cleanup", "default" };
});

// Add Controller
builder.Services.AddControllers();

var app = builder.Build();

app.UseForwardedHeaders();

app.UseMiddleware<ExceptionMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();

app.UseAuthorization();

HangfireDashboard hangfireDashboard = app.Services
    .GetRequiredService<IOptions<HangfireDashboard>>().Value;

app.UseHangfireDashboard("/auth/hangfire", new DashboardOptions
{
    Authorization = new[]
    {
        new BasicAuthAuthorizationFilter(new BasicAuthAuthorizationFilterOptions
        {
            RequireSsl = hangfireDashboard.Ssl, // Set 'true' in production for HTTPS
            SslRedirect = hangfireDashboard.SslRedirect, // Prevent https redirect loop on HTTP
            LoginCaseSensitive = true,
            Users = new[]
            {
                new BasicAuthAuthorizationUser
                {
                    Login = hangfireDashboard.Login,
                    PasswordClear = hangfireDashboard.Password
                }
            }
        })
    }
});

app.MapControllers();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = WriteHealthResponse,
}).AllowAnonymous();

await SeedData.SeedDatabase(app.Services);

app.Run();

static async Task WriteHealthResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";
    context.Response.StatusCode =
        report.Status == HealthStatus.Healthy
            ? StatusCodes.Status200OK
            : StatusCodes.Status503ServiceUnavailable;

    await context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            latencyMs = entry.Value.Data.TryGetValue("latencyMs", out object? latency)
                ? latency
                : null,
        }).ToArray(),
    });
}
