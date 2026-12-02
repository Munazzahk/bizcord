# HashiCorp Vault Integration

## Design

HashiCorp Vault 1.21.0 is used to manage the RabbitMQ connection string for the Presence Microservice.

The service retrieves the secret during startup through Vault's HTTP API using VaultSecretReader.

Vault uses:

- KV v2 secrets engine.
- Persistent file storage with a Docker volume.
- Three unseal key shares with a threshold of two.
- A scoped application token with an eight-hour TTL.
- A read-only policy named presence-read.

## Access Policy

```hcl
path "secret/data/presence-service" {
  capabilities = ["read"]
}
```

The application token cannot read other secret paths or modify the stored secret.

## Running Vault

Start Vault:

```powershell
docker compose up -d vault
```

Open http://localhost:8200.

For the initial setup, initialize Vault with three key shares and a threshold of two. Unseal Vault and configure the KV v2 secrets engine, the presence-service secret and the presence-read policy.

Generate a scoped application token:

```bash
vault token create -policy=presence-read -no-default-policy -ttl=8h
```

Supply the token through the VAULT_TOKEN environment variable.

Start the application:

```powershell
docker compose up -d --build
```

## Verification

```powershell
docker compose logs presence-service
curl.exe -i http://localhost:5001/health
```

Expected log:

RabbitMQ secret loaded successfully from Vault.

## Actual Test Results

Tested on December 2, 2026.

- Valid application token: HTTP 200.
- Invalid token: HTTP 403.
- Application startup with invalid token: rejected.
- Reading another secret path: denied.
- Writing to the secret path: denied.
- Restarting Vault: sealed successfully.
- Unsealing with existing keys: successful.
- Secret retrieval after restart: successful.
- Presence health endpoint: HTTP 200.

## Security and Limitations

The application fails closed when it cannot retrieve its required secret.

Root tokens, application tokens and unseal keys must never be committed to Git.

This is a local development configuration using HTTP and standard RabbitMQ credentials. Production deployment would require TLS, stronger credentials, automated authentication and token renewal.

Vault must be unsealed before the Presence Microservice starts.