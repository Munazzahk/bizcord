
using System.Net;
using System.Text.Json;

namespace PresenceMicroservice;

public static class VaultSecretReader
{
    public static async Task<string> GetRabbitMqConnectionStringAsync()
    {
        var address =
            Environment.GetEnvironmentVariable("VAULT_ADDR")
            ?? "http://localhost:8200";

        var token =
            Environment.GetEnvironmentVariable("VAULT_TOKEN")
            ?? throw new InvalidOperationException(
                "VAULT_TOKEN is missing.");

        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException(
                "VAULT_TOKEN is empty.");

        using var client = new HttpClient
        {
            BaseAddress = new Uri(address.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(5)
        };

        client.DefaultRequestHeaders.Add("X-Vault-Token", token);

        using var response = await client.GetAsync(
            "v1/secret/data/presence-service");

        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException(
                "Vault denied access. Check token, TTL and policy.");

        response.EnsureSuccessStatusCode();

        using var document = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var connectionString = document.RootElement
            .GetProperty("data")
            .GetProperty("data")
            .GetProperty("RabbitMqConnectionString")
            .GetString();

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "RabbitMQ connection string is missing.");

        Console.WriteLine(
            "RabbitMQ secret loaded successfully from Vault.");

        return connectionString;
    }
}
