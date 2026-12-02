
using EasyNetQ;

namespace MessageClient;

public sealed class RabbitMqMessageClient : IMessageClient, IDisposable
{
    private readonly IBus _bus;

    public RabbitMqMessageClient(string connectionString)
    {
        _bus = RabbitHutch.CreateBus(connectionString);
    }

    public async Task PublishAsync<T>(
        T message,
        CancellationToken cancellationToken = default)
    {
        const int maxAttempts = 3;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var timeout =
                CancellationTokenSource.CreateLinkedTokenSource(
                    cancellationToken);

            timeout.CancelAfter(TimeSpan.FromSeconds(2));

            try
            {
                await _bus.PubSub.PublishAsync(
                    message, timeout.Token);

                return;
            }
            catch (Exception ex) when (
                attempt < maxAttempts &&
                !cancellationToken.IsCancellationRequested)
            {
                var delay = TimeSpan.FromMilliseconds(
                    200 * Math.Pow(2, attempt - 1));

                Console.WriteLine(
                    $"Publish failed. Attempt {attempt}/{maxAttempts}. " +
                    $"Retrying in {delay.TotalMilliseconds} ms. " +
                    $"Error: {ex.GetType().Name}");

                await Task.Delay(delay, cancellationToken);
            }
        }
    }

    public Task SubscribeAsync<T>(
        string subscription,
        Func<T, Task> handler,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _bus.PubSub.SubscribeAsync<T>(
            subscription,
            handler,
            cancellationToken: cancellationToken);
    }

    public void Dispose()
    {
        _bus.Dispose();
    }
}
