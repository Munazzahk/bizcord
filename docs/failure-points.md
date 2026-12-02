# Failure Points – Presence Microservice

| Failure point | Consequence | Mitigation |
|---|---|---|
| RabbitMQ is unavailable | Events cannot be published or consumed | Retry |
| Slow message publishing | Message processing may be blocked | Timeout |
| Temporary network failure | Publishing may fail | Retry with exponential backoff |
| Publishing fails after presence is updated | Other services may not receive the update | Retry and error handling |
| Service restarts | In-memory presence data is lost | Persistent storage (future improvement) |
| Duplicate event delivery | Events may be published more than once | Idempotent processing (partial mitigation) |
| Out-of-order events | Older events may overwrite newer presence data | Existing timestamp comparison |

## Prioritization

RabbitMQ communication is the most critical external dependency of the Presence Microservice.

Retry and timeout policies are implemented in the MessageClient layer because communication failures are infrastructure concerns rather than business logic.

Persistent storage and guaranteed event delivery are considered future improvements.