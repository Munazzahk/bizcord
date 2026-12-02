
using MessageClient;
using Shared.Contracts.Events;
using System.Diagnostics;

namespace PresenceMicroservice.Tests;

public class RabbitMqReliabilityTests
{
    [Fact]
    public async Task Publish_WhenBrokerUnavailable_FailsWithinDeadline()
    {
        using var client = new RabbitMqMessageClient(
            "host=127.0.0.1:5679");

        var message = new PresenceUpdatedEvent
        {
            MessageId = Guid.NewGuid(),
            AuthorId = Guid.NewGuid(),
            LastActiveAtUtc = DateTime.UtcNow
        };

        var stopwatch = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<Exception>(
            () => client.PublishAsync(message));

        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < TimeSpan.FromSeconds(10),
            $"Publishing took {stopwatch.Elapsed.TotalSeconds} seconds.");
    }
}
