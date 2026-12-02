using PresenceMicroservice.Handlers;

namespace PresenceMicroservice;

public record PresenceResult(
    Guid UserId,
    DateTime LastActiveAtUtc
);

public class Query
{
    public PresenceResult? GetPresence(Guid userId)
    {
        if (PresenceMessageHandler.LastActive
            .TryGetValue(userId, out var lastActive))
        {
            return new PresenceResult(userId, lastActive);
        }

        return null;
    }
}