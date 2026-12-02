# Reliability

## Failure Point Analysis

The Presence Microservice depends on RabbitMQ for receiving and publishing integration events. Broker outages, temporary network failures and slow publishing are identified as critical failure points.

Additional failure points are documented in the microservice's failure-points.md file.

## Design Decisions

Reliability policies are implemented in RabbitMqMessageClient at the infrastructure layer to keep communication concerns separate from business logic.

The following measures are implemented:

- Retry: maximum of three publishing attempts.
- Timeout: two seconds per publishing attempt using cancellation tokens.
- Exponential backoff: delays of 200 and 400 milliseconds between attempts.
- Logging: failed attempts are logged.
- Error propagation: the final failure is propagated to the caller.

## Verification

Run:

```powershell
dotnet test --logger "console;verbosity=detailed"
```

RabbitMqReliabilityTests simulates an unavailable broker by connecting to port 5679.

The test verifies that publishing fails within ten seconds.

## Actual Test Results

Tested on December 2, 2026:

- Total tests: 2
- Passed: 2
- Failed: 0
- Broker failure test duration: approximately 7 seconds
- Build: successful

## Limitations

Retrying a publication may produce duplicate events. The timeout relies on cancellation support in EasyNetQ. The test verifies bounded failure, not successful recovery after a temporary outage.

Persistent storage, transactional outbox and guaranteed event delivery remain future improvements.