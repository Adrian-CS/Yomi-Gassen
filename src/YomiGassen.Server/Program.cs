using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using YomiGassen.Contracts;
using YomiGassen.Infrastructure;
using YomiGassen.Server;
using YomiGassen.Server.Identity;
using YomiGassen.Server.Persistence;
using YomiGassen.Server.Rooms;

const string GuestLimit = "guests";
const string ApiLimit = "api";

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.Configure<GameOptions>(builder.Configuration.GetSection(GameOptions.Section));
services.AddSingleton(TimeProvider.System);
services.AddDbContext<YomiDbContext>((provider, options) => options.UseNpgsql(
    provider.GetRequiredService<IConfiguration>().GetConnectionString("Yomi")
    ?? throw new InvalidOperationException("Falta la conexión ConnectionStrings:Yomi.")));

services.AddSingleton<GuestTokens>();
services.AddSingleton<ConnectionLimiter>();
services.AddSingleton<RoomRegistry>();
services.AddSingleton<MatchQueue>();
services.AddHostedService(provider => provider.GetRequiredService<MatchQueue>());
services.AddSingleton<LeaderboardRefresher>();
services.AddHostedService(provider => provider.GetRequiredService<LeaderboardRefresher>());
services.AddSingleton<MatchSaver>();
services.AddHostedService(provider => provider.GetRequiredService<MatchSaver>());
services.AddSignalR();
services.AddHealthChecks();
services.AddOpenApi();

services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<GuestTokens>((options, tokens) =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = tokens.ValidationParameters;
    options.Events = new JwtBearerEvents
    {
        // Un WebSocket del navegador no puede enviar cabeceras: SignalR pasa el token en la URL.
        OnMessageReceived = context =>
        {
            if (context.HttpContext.Request.Path.StartsWithSegments(HubRoutes.Game))
            {
                context.Token = context.Request.Query["access_token"].FirstOrDefault() ?? context.Token;
            }

            return Task.CompletedTask;
        },
    };
});
services.AddAuthorization();

services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    AddPerMinute(GuestLimit, 30);
    AddPerMinute(ApiLimit, 240);

    void AddPerMinute(string policy, int permits) => limiter.AddPolicy(policy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) }));
});

services.AddCors(cors => cors.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Detrás de un proxy, la IP del cliente llega en X-Forwarded-For. Se activa solo si hay uno delante;
// si no, cualquiera podría inventarse su IP y saltarse los límites.
var behindProxy = builder.Configuration.GetValue<bool>("BehindProxy");
if (behindProxy)
{
    services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<YomiDbContext>().Database.MigrateAsync();
}

if (behindProxy)
{
    app.UseForwardedHeaders();
}

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapPost(HubRoutes.Guests, (GuestTokens tokens) => tokens.Issue()).RequireRateLimiting(GuestLimit);
app.MapGroup("").RequireRateLimiting(ApiLimit).MapRanking();
app.MapOpenApi();
app.MapHub<GameHub>(HubRoutes.Game);
app.MapHealthChecks("/health");

app.Run();
