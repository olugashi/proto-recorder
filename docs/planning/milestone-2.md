# Milestone 2: Record

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-201 Transport packages: receive and send (**hard**) | REC-012, REC-050 | `software-architect`, `adapter-developer` | `dotnet test tests/MessageTransport.Tests`, with a broker | Done, reviewed |
| T-202 Filter language | REC-013 | `core-developer` | `dotnet test tests/Recorder.Core.Tests`, with the results of proto-monitor | Done, reviewed |
| T-203 Recording service (**hard**) | REC-011 to REC-013 | `core-developer` | The same | Done, reviewed |
| T-204 Recording files | REC-012, REC-014 | `adapter-developer` | `dotnet test tests/Recorder.Storage.Tests` | Done, reviewed |
| T-205 Settings and API | REC-010 to REC-014 | `host-developer` | `dotnet test tests/Integration` | Done, reviewed |
| T-206 Screens. **Read:** `docs/ux/record.md`, `docs/ux/icd.md`, `docs/ux/guidelines.md` | REC-010 to REC-014 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done, reviewed |
| T-207 Load, crash and broker stop | REC-012 | `qa-engineer` | QA report in this file | Done, reviewed |

## QA report

Reference computer: 4 cores of an Intel Xeon at 2.30 GHz, 16 GB of memory, Linux. The broker (RabbitMQ 3.12), the sender and the recorder ran on it together.

| Check | Result |
| --- | --- |
| `tests/Load`: 5,000 messages per second of 1 KB for 10 minutes | 2,999,979 sent, 2,999,979 recorded, no gap, 4.1 GB. The recorder used 150 MB of memory |
| `tests/Load`: 20,000 messages per second for 15 seconds | 299,924 sent, 299,924 recorded, no gap |
| Program killed during a recording | `RecordingApiTests`: all 1,000 messages that were sent two seconds before are there |
| Whole flow in Chromium, with a broker: connect, choose, filter, record, reload the page, stop, export, import, rename, delete | Works |
| Broker stopped and started during a recording | The tool connected again. The recording has a gap for the lost connection, and one until the exchange existed again |
| Independent review | 12 findings, 4 of them blocking. All are fixed or documented, most of them with a test that repeats the situation |

The 10-minute load check ran before the fixes of the review. After them, 5,000 messages per second were checked again for 20 seconds: 99,987 sent and recorded.

Known limits: an exchange that is deleted and created again within a second is not noticed. An ICD has addresses only for transports with the parts `exchange` and `routing_key`.
