using System.Collections.Concurrent;
using MessageClient;
using Shared.Contracts.Sagas;
using PresenceMicroservice.Handlers;

namespace PresenceMicroservice.Sagas;

public record UserBanState(Guid SagaId, Guid UserId, string Status, DateTime? PreviousPresence, string? Reason = null);

public sealed class UserBanRepository
{
    private readonly ConcurrentDictionary<Guid, UserBanState> states = new();
    public UserBanState? Get(Guid id) => states.GetValueOrDefault(id);
    public void Save(UserBanState state) => states[state.SagaId] = state;
}

public sealed class UserBanSaga(IMessageClient bus, UserBanRepository repository) : BackgroundService
{
    private readonly SemaphoreSlim gate = new(1);
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await bus.SubscribeAsync<ChannelsRemoved>("presence-ban-success", m => Finish(m.SagaId, m.UserId, null), ct);
        await bus.SubscribeAsync<ChannelRemovalFailed>("presence-ban-failure", m => Finish(m.SagaId, m.UserId, m.Reason), ct);
        await bus.SubscribeAsync<InitiateUserBan>("presence-ban-start", Start, ct);
        await Task.Delay(Timeout.Infinite, ct);
    }
    private async Task Start(InitiateUserBan m)
    {
        await gate.WaitAsync();
        try
        {
            var existing = repository.Get(m.SagaId);
            if (existing is not null && existing.Status != "Pending") return;
            if (existing is null)
            {
                lock (PresenceMessageHandler.PresenceLock)
                {
                    if (!PresenceMessageHandler.Suspended.TryAdd(m.UserId, m.SagaId))
                    {
                        repository.Save(new(m.SagaId, m.UserId, "Rejected", null, "User already suspended"));
                        return;
                    }
                    DateTime? previous = PresenceMessageHandler.LastActive.TryRemove(m.UserId, out var time) ? time : null;
                    repository.Save(new(m.SagaId, m.UserId, "Pending", previous));
                }
            }
            await bus.PublishAsync(new RemoveUserFromChannels(m.SagaId, m.UserId, m.SimulateFailure));
            Console.WriteLine($"Saga {m.SagaId}: presence suspended; channel removal requested");
        }
        finally { gate.Release(); }
    }
    private async Task Finish(Guid id, Guid userId, string? reason)
    {
        await gate.WaitAsync();
        try
        {
            var state = repository.Get(id);
            if (state is null || state.UserId != userId || state.Status != "Pending") return;
            if (reason is not null)
            {
                lock (PresenceMessageHandler.PresenceLock)
                {
                    if (state.PreviousPresence is DateTime previous)
                        PresenceMessageHandler.LastActive[userId] = previous;
                    PresenceMessageHandler.Suspended.TryRemove(userId, out _);
                }
            }
            repository.Save(state with { Status = reason is null ? "Completed" : "Compensated", Reason = reason });
            Console.WriteLine($"Saga {id}: {repository.Get(id)!.Status}");
        }
        finally { gate.Release(); }
    }
}

// Local test participant, not the real Channel Service.
public sealed class ChannelSimulator(IMessageClient bus) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await bus.SubscribeAsync<RemoveUserFromChannels>("demo-channel-ban", async m =>
        {
            if (m.SimulateFailure)
                await bus.PublishAsync(new ChannelRemovalFailed(m.SagaId, m.UserId, "Simulated channel failure"), ct);
            else
                await bus.PublishAsync(new ChannelsRemoved(m.SagaId, m.UserId), ct);
        }, ct);
        await Task.Delay(Timeout.Infinite, ct);
    }
}
