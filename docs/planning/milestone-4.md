# Milestone 4: Replay

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-401 Labels and the state of a sender in the transport packages | REC-032 | `adapter-developer` | `dotnet test tests/MessageTransport.Tests` | Done, reviewed |
| T-402 Guard, history and replay (**hard**) | REC-030 to REC-033 | `core-developer` | `dotnet test tests/Recorder.Core.Tests` and `tests/Recorder.Architecture.Tests` | Done, reviewed |
| T-403 API | REC-030 to REC-033 | `host-developer` | `dotnet test tests/Integration` | Done, reviewed |
| T-404 Dialog and screen. **Read:** `docs/ux/replay.md`, `docs/ux/guidelines.md` | REC-030 to REC-033 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done |
| T-405 Precision of the timing | REC-031 | `qa-engineer` | QA report in this file | Done |

## QA report

On 4 cores, with RabbitMQ on the same computer.

| Check | Result |
| --- | --- |
| 20,000 messages with their original intervals, at 1,000 per second | All left within 10 ms of their planned time (99.93% in an earlier run), and all arrived. Distance of the arrival from the recorded interval: 1 ms for half of them, 2.5 ms for 99%, 47 ms at most |
| Pause, stop or "Allow sending" off while the broker reads nothing for 3 s | At most 83 messages that were already on their way arrive afterwards |
| Stop while the broker reads nothing | Ends after 8 s at most, and nothing arrives after the connection is closed |
| 800 messages of 4 MB, as fast as possible | At most 483 MB of memory |
| The program is killed during a replay | The history has the count of up to 5 s before |
| The screens in a browser with the real program and RabbitMQ | Allow sending, replay, pause, next message, continue, stop, and a single message. A recording at the same time left out all sent messages. No error |
| Independent review of the core, transport and API | 12 findings, 2 of them blocking. All are fixed, most of them with a test |

Not checked: a real memory or disk alarm of RabbitMQ (simulated with a proxy that stops reading), Firefox and Safari, a screen reader, and windows that are narrower than 1280 pixels. The UI had no independent review.

To repeat it: generate a recording as in [milestone 3](milestone-3.md), then `dotnet run -c Release --project tests/Load -- replay <address of the program> 10`.
