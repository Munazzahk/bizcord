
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

var app = builder.Build();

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
