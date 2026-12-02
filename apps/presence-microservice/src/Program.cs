using PresenceMicroservice.Sagas;
using Shared.Contracts.Sagas;
using Shared.Contracts.Events;
using MessageClient;
using PresenceMicroservice;
using PresenceMicroservice.Handlers;

var builder = WebApplication.CreateBuilder(args);

var rabbitMqConnection =
    await VaultSecretReader.GetRabbitMqConnectionStringAsync();

builder.Services.AddSingleton<IMessageClient>(
    _ => new RabbitMqMessageClient(rabbitMqConnection));

builder.Services.AddSingleton<PresenceMessageHandler>();
builder.Services.AddHostedService<MessagePostedConsumer>();

builder.Services.AddSingleton<UserBanRepository>();
if (builder.Configuration.GetValue<bool>("SagaDemo:Enabled"))
    builder.Services.AddHostedService<ChannelSimulator>();
builder.Services.AddHostedService<UserBanSaga>();

builder.Services
    .AddGraphQLServer()
    .AddQueryType<Query>();


var app = builder.Build();

// Local demo endpoints are disabled unless explicitly enabled.
if (app.Configuration.GetValue<bool>("SagaDemo:Enabled"))
{
    app.MapPost("/demo/saga/{userId:guid}", async (Guid userId, bool fail, IMessageClient bus) =>
    {
        var id = Guid.NewGuid();
        await bus.PublishAsync(new InitiateUserBan(id, userId, fail));
        return Results.Accepted($"/demo/saga/{id}", new { sagaId = id });
    });
    app.MapGet("/demo/saga/{id:guid}", (Guid id, UserBanRepository repo) =>
        repo.Get(id) is UserBanState state ? Results.Ok(state) : Results.NotFound());
    app.MapPost("/demo/presence/{userId:guid}", async (Guid userId, IMessageClient bus) =>
    {
        await bus.PublishAsync(new MessagePostedEvent { MessageId = Guid.NewGuid(), ChannelId = Guid.NewGuid(), AuthorId = userId, Content = "Saga demo", PostedAt = DateTime.UtcNow });
        return Results.Accepted();
    });
}


app.MapGet("/health", () =>
    Results.Ok(new { status = "healthy" }));

app.MapGet("/api/presence/{userId:guid}", (Guid userId) =>
    GetPresence(userId));

app.MapGet("/api/presence/me", (HttpContext context) =>
{
    var userIdHeader = context.Request.Headers["X-UserId"].ToString();

    if (!Guid.TryParse(userIdHeader, out var userId))
        return Results.Unauthorized();

    return GetPresence(userId);
});

app.MapGet("/api/internal/presence/{userId:guid}",
    (Guid userId, HttpContext context) =>
    {
        var role = context.Request.Headers["X-Role"].ToString();

        if (role != "internal-service")
            return Results.StatusCode(403);

        return GetPresence(userId);
    });

app.MapGraphQL("/graphql");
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
