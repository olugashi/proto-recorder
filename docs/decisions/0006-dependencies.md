# 0006: Dependencies and UI stack

**Status:** Accepted

**Context:** Each dependency needs approval. A closed network must have all of them.

**Decision:**

| Dependency | License | Used for | Already in the family |
| --- | --- | --- | --- |
| `Google.Protobuf` | BSD 3-Clause | Definitions | Yes |
| `RabbitMQ.Client` | Apache 2.0 or MPL 2.0 | Transport | Yes |
| `Microsoft.Data.Sqlite` | MIT | Recordings | **New** |
| React, MUI, Zustand, SignalR client | MIT | UI, same look as proto-monitor | Yes |
| `@tanstack/react-virtual` | MIT | Tables with many rows | **New** |
| xUnit, Vitest | Apache 2.0, MIT | Tests | Yes |
| Playwright | Apache 2.0 | End-to-end tests | **New**, not in the product |

Integration tests use a real RabbitMQ that CI starts as a service, so no test library for containers is needed.

**Consequences:** The program looks and works like proto-monitor. The versions are fixed in one file when the projects are created.
