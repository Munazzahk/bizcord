# User ban saga

The detailed W46 task asks for the existing MessageClient rather than a saga framework, despite the Rebus heading. We use orchestration in Presence Service because one coordinator makes the order and compensation explicit.

Happy path: InitiateUserBan -> suspend presence and save previous timestamp -> RemoveUserFromChannels -> ChannelsRemoved -> Completed.

Failure path: InitiateUserBan -> suspend presence -> RemoveUserFromChannels -> ChannelRemovalFailed -> restore previous timestamp and remove suspension -> Compensated. An already suspended user is rejected without changing existing state.

All messages carry SagaId and UserId. UserBanRepository retains state between messages in memory. The channel participant is a local simulator using real RabbitMQ messages, not an implementation of the actual Channel Service. The simulator and demo HTTP endpoints are disabled by default. Do not enable them in production.

## Verification (PowerShell)

With Vault unsealed and VAULT_TOKEN set:

```powershell
$env:SAGA_DEMO = 'true'
docker compose up -d --build
$user = [guid]::NewGuid()
Invoke-RestMethod -Method Post "http://localhost:5001/demo/presence/$user"
Start-Sleep -Seconds 2
Invoke-RestMethod "http://localhost:5001/api/presence/$user"
$saga = Invoke-RestMethod -Method Post "http://localhost:5001/demo/saga/${user}?fail=true"
Start-Sleep -Seconds 2
Invoke-RestMethod "http://localhost:5001/demo/saga/$($saga.sagaId)"
Invoke-RestMethod "http://localhost:5001/api/presence/$user"
$saga = Invoke-RestMethod -Method Post "http://localhost:5001/demo/saga/${user}?fail=false"
Start-Sleep -Seconds 2
Invoke-RestMethod "http://localhost:5001/demo/saga/$($saga.sagaId)"
curl.exe -i "http://localhost:5001/api/presence/$user"
```

Expected: first saga Compensated and original presence restored; second saga Completed and presence returns 404. Poll again if asynchronous processing is still pending. Actual results must be verified locally.

Disable demo after testing: `$env:SAGA_DEMO = 'false'` then `docker compose up -d --force-recreate presence-service`.

Limitations: in-memory state and suspension are lost on restart; no transactional outbox, durable recovery, timeout compensation or real channel membership changes. A broker failure can leave a saga pending. Duplicate terminal events are ignored; this is not an exactly-once implementation.
