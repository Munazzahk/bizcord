namespace Shared.Contracts.Sagas;
public record InitiateUserBan(Guid SagaId, Guid UserId, bool SimulateFailure);
public record RemoveUserFromChannels(Guid SagaId, Guid UserId, bool SimulateFailure);
public record ChannelsRemoved(Guid SagaId, Guid UserId);
public record ChannelRemovalFailed(Guid SagaId, Guid UserId, string Reason);
