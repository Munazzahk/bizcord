# Bizcord – Presence Microservice

## Mandatory Assignment 2 – System Integration (W43–W47)

The Presence Microservice extends the implementation from Mandatory Assignment 1. It consumes `MessagePostedEvent` messages through RabbitMQ, tracks the author's last activity in UTC, and publishes `PresenceUpdatedEvent`. Assignment 2 adds gateway routing, authorization, reliability, Vault, a user-ban saga, log collection and GraphQL.

## Architecture and design decisions

| Week | Implementation | Further documentation |
|---|---|---|
| W43 | Ocelot API Gateway, JWT scopes and claim forwarding | [Gateway configuration](docs/gateway.md) |
| W44 | Failure analysis, bounded publishing timeout and retry with exponential backoff | [Failure points](docs/failure-points.md), [Reliability](docs/reliability.md) |
| W45 | JWT validation at the receiving service, role-based internal access, Vault KV v2 and scoped read-only token | [Vault](docs/vault.md) |
| W46 | Orchestrated user-ban saga with compensation over the existing MessageClient | [Saga](docs/saga.md) |
| W47 | Fluentd log collector and HotChocolate GraphQL presentation layer | See sections below |

Earlier design: [Analysis](docs/analysis.md) and [Design](docs/design.md).

The gateway routes HTTP requests to Presence Service. The service independently validates bearer tokens, so direct calls cannot bypass the endpoint policies by supplying forged identity headers. RabbitMQ provides asynchronous communication through the shared MessageClient and Shared.Contracts packages. Vault supplies the RabbitMQ connection string at startup. REST and GraphQL read the same in-memory presence state. Fluentd tails Docker JSON logs and emits parsed records to stdout.

## Prerequisites

- .NET 10 SDK, Docker Desktop with Linux containers, Git and PowerShell.
- The teaching [API Gateway repository](https://github.com/patrickstolc/api-gateway), cloned alongside this repository.
- Ports 5001 (Presence), 8080 (Gateway), 8200 (Vault), 5672 and 15672 (RabbitMQ) available.

## Run locally

Run from the Bizcord repository root. Start the infrastructure first:

```powershell
docker compose up -d vault rabbitmq fluentd
```

Open http://localhost:8200. On first use, initialize Vault with three key shares and threshold two. Save the root token and unseal keys securely outside the repository. Unseal with two different keys. On subsequent Vault restarts, unseal again; do not initialize again.

For first-time configuration, enter the Vault container:

```powershell
docker compose exec vault sh
```

Inside the container, run the following, entering the root token interactively at login:

```sh
vault login
vault secrets enable -path=secret kv-v2
vault kv put secret/presence-service RabbitMqConnectionString="host=rabbitmq;username=guest;password=guest"
printf 'path "secret/data/presence-service" { capabilities = ["read"] }' | vault policy write presence-read -
exit
```

The enable command is only required if the secrets engine does not already exist. Create a fresh scoped application token in PowerShell (log in as root interactively first if needed):

```powershell
docker compose exec vault vault login
$env:VAULT_TOKEN = (docker compose exec -T vault vault token create -policy=presence-read -no-default-policy -ttl=8h -format=json | ConvertFrom-Json).auth.client_token
$env:JWT_SIGNING_KEY = (Get-Content ..\api-gateway\src\appsettings.Development.json -Raw | ConvertFrom-Json).AuthenticationProviderKey
$env:SAGA_DEMO = 'false'
if (-not $env:VAULT_TOKEN -or -not $env:JWT_SIGNING_KEY) { throw 'Required configuration missing' }
docker compose up -d --build presence-service
curl.exe -i http://localhost:5001/health
```

The service should return HTTP 200. If Vault is sealed, startup fails closed; unseal it and start the service again. Never use `docker compose down -v` unless intentionally deleting persistent data.

### Gateway setup

The existing `docs/gateway.md` contains the Ocelot route JSON. Copy its JSON content into `src/Configuration/ocelot.presence.json` in the teaching gateway repository (or use the standalone route JSON if included in this repository). Do not edit the generated `ocelot.json`. Rebuild the gateway from its own repository:

```powershell
cd ..\api-gateway
docker compose up -d --build
cd ..\bizcord
curl.exe -i http://localhost:8080/health/presence
```

## API and security (W43/W45)

| Gateway route | Direct service route | Requirement |
|---|---|---|
| `/health/presence` | `/health` | Public |
| `/presence/me` | `/api/presence/me` | JWT with `presence.read` |
| `/presence/{userId}` | `/api/presence/{userId}` | JWT with `presence.read` |
| `/internal/presence/{userId}` | `/api/internal/presence/{userId}` | JWT role `internal-service` |
| Not configured | `/graphql` | JWT with `presence.read` |

The gateway removes incoming `X-UserId` and `X-Role` headers and forwards claims on the configured routes. Presence Service independently validates the signature and lifetime and reads `sub`, `scope` and `role` from the validated JWT rather than trusting headers. `/me` uses the authenticated subject. Unknown presence returns 404. The classroom configuration uses a shared symmetric key and disables issuer/audience validation to match the teaching gateway. The faucet is for local testing only.

### Verification (PowerShell)

Enable the local saga simulator and demo endpoints temporarily to seed a user:

```powershell
$env:SAGA_DEMO = 'true'
docker compose up -d --no-deps --force-recreate presence-service
Start-Sleep -Seconds 5
$userId = [guid]::NewGuid().ToString()
function New-TestToken($claims) {
    $body = @{ claims = $claims } | ConvertTo-Json -Compress
    (Invoke-RestMethod -Method Post -Uri 'http://localhost:8080/faucet' -ContentType 'application/json' -Body $body).value
}
$validToken = New-TestToken @{ sub=$userId; scope='presence.read' }
$wrongToken = New-TestToken @{ sub=$userId; scope='channel.read' }
$serviceToken = New-TestToken @{ sub='channel-service'; role='internal-service' }
Invoke-RestMethod -Method Post "http://localhost:5001/demo/presence/$userId"
Start-Sleep -Seconds 2
```

```powershell
curl.exe -i http://localhost:5001/api/presence/me
curl.exe -i -H 'X-Role: internal-service' "http://localhost:5001/api/internal/presence/$userId"
curl.exe -i -H "Authorization: Bearer $wrongToken" http://localhost:5001/api/presence/me
curl.exe -i -H "Authorization: Bearer $validToken" http://localhost:8080/presence/me
curl.exe -i -H "Authorization: Bearer $validToken" "http://localhost:5001/api/internal/presence/$userId"
curl.exe -i -H "Authorization: Bearer $serviceToken" "http://localhost:8080/internal/presence/$userId"
curl.exe -i http://localhost:5001/graphql
curl.exe -i -H "Authorization: Bearer $validToken" -H 'X-Role: internal-service' "http://localhost:5001/api/internal/presence/$userId"
```

## Reliability (W44)

The MessageClient bounds each publish attempt to two seconds and retries up to three total attempts with 200 ms and 400 ms backoff. Cancellation is propagated. This reduces the effect of transient broker failures but does not guarantee delivery or exactly-once processing. A broker-unavailable test passed within the ten-second deadline (approximately seven seconds). See the linked reliability and failure-point documents.

## Saga (W46)

The user-ban saga coordinates suspension of presence and a channel-removal request. A successful response completes the saga; a failure restores the previous presence timestamp and removes the suspension. Messages carry a SagaId and UserId. An in-memory repository retains state between messages. The channel participant is a simulator using real RabbitMQ messages, not the actual Channel Service. Orchestration was chosen to make ordering and compensation explicit. The detailed W46 instructions specify the existing MessageClient rather than a saga framework, despite the Rebus wording in the assignment heading; this implementation follows the detailed instructions and does not use Rebus.

With the demo enabled and the seeded user above:

```powershell
$saga = Invoke-RestMethod -Method Post "http://localhost:5001/demo/saga/${userId}?fail=true"
Start-Sleep -Seconds 3
Invoke-RestMethod "http://localhost:5001/demo/saga/$($saga.sagaId)"
curl.exe -i -H "Authorization: Bearer $validToken" "http://localhost:5001/api/presence/$userId"
$saga = Invoke-RestMethod -Method Post "http://localhost:5001/demo/saga/${userId}?fail=false"
Start-Sleep -Seconds 3
Invoke-RestMethod "http://localhost:5001/demo/saga/$($saga.sagaId)"
curl.exe -i -H "Authorization: Bearer $validToken" "http://localhost:5001/api/presence/$userId"
```

Expected: Compensated and HTTP 200, then Completed and HTTP 404. Poll the saga endpoint again if processing is pending. The authenticated commands here supersede older unauthenticated examples in the saga document.

## GraphQL (W47)

HotChocolate exposes a query that lets clients select the fields they need. The query reads the same presence store as REST and requires the `PresenceRead` authorization policy. Seed a fresh user if the previous saga removed its presence, then query:

```powershell
$userId = [guid]::NewGuid().ToString()
$validToken = New-TestToken @{ sub=$userId; scope='presence.read' }
Invoke-RestMethod -Method Post "http://localhost:5001/demo/presence/$userId"
Start-Sleep -Seconds 2
$body = @{ query = "query { presence(userId: `"$userId`") { userId lastActiveAtUtc } }" } | ConvertTo-Json -Compress
Invoke-RestMethod -Method Post -Uri 'http://localhost:5001/graphql' -Headers @{ Authorization = "Bearer $validToken" } -ContentType 'application/json' -Body $body | ConvertTo-Json -Depth 10
```

A query selecting only `userId` returns only that field. Unknown users return null. An authenticated query returning both fields was verified after JWT protection was added.

## Logging sidecar (W47)

Fluentd runs as a separate container using `fluentd/fluent.conf`. It tails Docker JSON log files through a read-only mount, parses timestamps and emits records to stdout. Presence uses the `json-file` driver; Fluentd uses the `local` driver to avoid reading its own output. `read_from_head false` avoids replaying historical logs on first discovery. The collector has node-wide visibility rather than strict per-service isolation.

To verify, trigger a new demo saga after Fluentd has discovered the Presence log file, then run:

```powershell
$presenceId = docker inspect --format '{{.Id}}' bizcord-presence
docker compose logs fluentd | Select-String -SimpleMatch $presenceId | Select-Object -Last 10
```

Observed records on December 2, 2026 included `presence suspended; channel removal requested` and `Compensated` for the same saga ID, confirming collection from Presence Service.

## Verification results – December 2, 2026

| Check | Observed result |
|---|---|
| Direct and gateway health | HTTP 200 |
| Gateway invalid/missing token and wrong scope | 401 / 403 |
| Direct request without token | 401 |
| Forged role header without token | 401 |
| Wrong scope | 403 |
| Valid token through gateway | 200 |
| Ordinary user accessing internal endpoint | 403 |
| Internal-service token through gateway | 200 |
| GraphQL without token | 401 |
| Ordinary token with forged role header | 403 |
| Vault scoped read, invalid token, other path and write | 200; unauthorized operations denied |
| Vault restart and manual unseal | Secret persisted and service recovered |
| Reliability tests (earlier run) | 2 tests passed |
| Saga failure and success paths | Compensated / Completed |
| Fluentd | Presence saga logs collected |
| Authenticated GraphQL | User ID and UTC timestamp returned |

## Finish testing and stop

```powershell
$env:SAGA_DEMO = 'false'
docker compose up -d --no-deps --force-recreate presence-service
Start-Sleep -Seconds 5
curl.exe -i -X POST "http://localhost:5001/demo/presence/$userId"
dotnet build
dotnet test
```

The demo route should return 404. These final commands are recommended before submission; the earlier test results above do not claim a new full test run after all changes. Stop with `docker compose down` when finished.

## Limitations and future work

- Presence and saga state are in memory; restart recovery, durable saga storage, timeout compensation and transactional outbox are not implemented. The channel participant is simulated.
- Local classroom JWT key, faucet, HTTP transport and default RabbitMQ credentials are not production security. Direct service port remains exposed for the exercise. Production requires network isolation, TLS, stronger credentials, issuer/audience validation and controlled token issuance. Scope-authorized users can read other users' presence by ID.
- Vault requires manual unseal and token renewal. Application startup fails if the secret cannot be retrieved.
- Fluentd has access to other container logs and is not a centralized durable logging platform. Early logs may be missed; production needs scoped access, retention and persistent collection offsets.
- Health is a basic liveness endpoint, not a complete dependency readiness check.

Never commit Vault tokens, unseal keys, private credentials or local environment files.
