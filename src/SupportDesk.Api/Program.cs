using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using SupportDesk.Api.Data;
using SupportDesk.Api.Hubs;
using SupportDesk.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration section is missing.");

// The placeholder in appsettings.json is long enough to pass a length check,
// so reject it by name: it is public on GitHub.
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32 || jwt.Key.StartsWith("REPLACE_"))
    throw new InvalidOperationException("Set Jwt:Key to your own secret of at least 32 characters (user-secrets or environment variable).");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// The tenant comes from the signed token; AppDbContext filters on it.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddScoped<AuthService>();

// RAG assistant microservice (Flask). AssistantController proxies to it
// after JWT auth; 30s timeout so a slow model call fails clearly.
builder.Services.Configure<AssistantOptions>(
    builder.Configuration.GetSection(AssistantOptions.SectionName));
var assistant = builder.Configuration
    .GetSection(AssistantOptions.SectionName).Get<AssistantOptions>()
    ?? new AssistantOptions();
builder.Services.AddHttpClient("Assistant", client =>
{
    client.BaseAddress = new Uri(assistant.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        // Browsers cannot set an Authorization header on a WebSocket,
        // so the SignalR client passes the JWT as an access_token
        // query-string value. Accept it only for hub paths; REST
        // endpoints still require the header.
        options.Events = new JwtBearerEvents
        {
            // A token lives for 15 minutes. Check the account on every use so
            // a role change or deactivation takes effect at once.
            OnTokenValidated = async context =>
            {
                var principal = context.Principal!;
                _ = int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var account = await db.Users
                    .IgnoreQueryFilters()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.IsActive, u.Role, u.TenantId })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (account is null || !account.IsActive ||
                    account.TenantId != principal.GetTenantId() ||
                    !principal.IsInRole(account.Role.ToString()))
                {
                    context.Fail("This session is out of date.");
                }
            },
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) &&
                    context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

// The React client runs on a different origin in development
// (Vite on http://localhost:5173), so the browser needs CORS.
// Only the local dev origins are allowed; widen this deliberately
// when the frontend gets a real deployment origin.
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins("http://localhost:5173", "http://127.0.0.1:5173")
            .AllowAnyHeader()
            .AllowAnyMethod()
            // SignalR's negotiate request is credentialed; this is
            // safe here because origins are an explicit allow-list.
            .AllowCredentials());
});

builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddSingleton<TicketRealtimeNotifier>();
builder.Services.AddSingleton<HubConnections>();
builder.Services.AddProblemDetails();

// Slows down password guessing and invite-code guessing, per client address.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "Too many attempts. Wait a minute and try again." },
            cancellationToken);
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>()
                .GetValue("RateLimiting:AuthPermitPerMinute", 20),
            Window = TimeSpan.FromMinutes(1)
        }));
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Enums travel as names ("High", "InProgress") so the React client
        // never has to know the numeric values.
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "SupportDesk AI API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter the JWT access token."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Creates or updates the database on start. Switched on by the local launch
// profile; a real deployment should run migrations as its own step.
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Unexpected errors are logged in full but the caller only gets a short
// message, never a stack trace.
app.UseExceptionHandler(errors => errors.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    context.Response.StatusCode = error is BadHttpRequestException bad
        ? bad.StatusCode
        : StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { message = "Something went wrong. Please try again." });
}));

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHttpsRedirection();
}

app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();
app.MapHub<TicketHub>("/hubs/tickets");

app.Run();

// Lets the integration tests start the whole app.
public partial class Program
{
}
