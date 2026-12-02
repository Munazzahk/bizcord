
using PresenceMicroservice.Sagas;
using Shared.Contracts.Sagas;
using Shared.Contracts.Events;
using MessageClient;
using PresenceMicroservice;
using PresenceMicroservice.Handlers;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Vault and RabbitMQ
var rabbitMqConnection =
    await VaultSecretReader.GetRabbitMqConnectionStringAsync();

builder.Services.AddSingleton<IMessageClient>(
    _ => new RabbitMqMessageClient(rabbitMqConnection));

builder.Services.AddSingleton<PresenceMessageHandler>();
builder.Services.AddHostedService<MessagePostedConsumer>();

// Saga
builder.Services.AddSingleton<UserBanRepository>();

if (builder.Configuration.GetValue<bool>("SagaDemo:Enabled"))
    builder.Services.AddHostedService<ChannelSimulator>();

builder.Services.AddHostedService<UserBanSaga>();

// GraphQL
builder.Services
    .AddGraphQLServer()
    .AddQueryType<Query>();

// JWT authentication
var signingKey = builder.Configuration["AuthenticationProviderKey"];

if (string.IsNullOrWhiteSpace(signingKey))
    throw new InvalidOperationException(
        "AuthenticationProviderKey is required.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(signingKey)),
                NameClaimType = "sub",
                RoleClaimType = "role",
                ClockSkew = TimeSpan.Zero
            };
    });

// Authorization policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("PresenceRead", policy =>
        policy.RequireAuthenticatedUser()
            .RequireAssertion(context =>
                context.User.FindAll("scope")
                    .SelectMany(c => c.Value.Split(
                        ' ', StringSplitOptions.RemoveEmptyEntries))
                    .Contains("presence.read")));

    options.AddPolicy("InternalService", policy =>
        policy.RequireAuthenticatedUser()
            .RequireRole("internal-service"));
});

// Build after all service registrations
var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// Local demo endpoints
if (app.Configuration.GetValue<bool>("SagaDemo:Enabled"))
{
    app.MapPost("/demo/saga/{userId:guid}",
        async (Guid userId, bool fail, IMessageClient bus) =>
        {
            var id = Guid.NewGuid();

            await bus.PublishAsync(
                new InitiateUserBan(id, userId, fail));

            return Results.Accepted(
                $"/demo/saga/{id}", new { sagaId = id });
        });

    app.MapGet("/demo/saga/{id:guid}",
        (Guid id, UserBanRepository repo) =>
            repo.Get(id) is UserBanState state
                ? Results.Ok(state)
                : Results.NotFound());

    app.MapPost("/demo/presence/{userId:guid}",
        async (Guid userId, IMessageClient bus) =>
        {
            await bus.PublishAsync(new MessagePostedEvent
            {
                MessageId = Guid.NewGuid(),
                ChannelId = Guid.NewGuid(),
                AuthorId = userId,
                Content = "Saga demo",
                PostedAt = DateTime.UtcNow
            });

            return Results.Accepted();
        });
}

// Public health endpoint
app.MapGet("/health", () =>
    Results.Ok(new { status = "healthy" }));

// Protected REST endpoints
app.MapGet("/api/presence/{userId:guid}",
    (Guid userId) => GetPresence(userId))
    .RequireAuthorization("PresenceRead");

app.MapGet("/api/presence/me", (HttpContext context) =>
{
    var subject = context.User.FindFirst("sub")?.Value;

    if (!Guid.TryParse(subject, out var userId))
        return Results.Unauthorized();

    return GetPresence(userId);
})
.RequireAuthorization("PresenceRead");

// Internal service endpoint
app.MapGet("/api/internal/presence/{userId:guid}",
    (Guid userId) => GetPresence(userId))
    .RequireAuthorization("InternalService");

// Protected GraphQL endpoint
app.MapGraphQL("/graphql")
    .RequireAuthorization("PresenceRead");

app.Run();

static IResult GetPresence(Guid userId)
{
    if (PresenceMessageHandler.LastActive.TryGetValue(
        userId, out var lastActive))
    {
        return Results.Ok(new
        {
            UserId = userId,
            LastActiveAtUtc = lastActive
        });
    }

    return Results.NotFound();
}
