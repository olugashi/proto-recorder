# Milestone 3: Search

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-301 One filter language for all levels (**hard**) | REC-021 | `core-developer` | `dotnet test tests/Recorder.Core.Tests` | Done, reviewed |
| T-302 Read recordings | REC-020 | `adapter-developer` | `dotnet test tests/Recorder.Storage.Tests` | Done, reviewed |
| T-303 Search service and API (**hard**) | REC-020, REC-021 | `core-developer`, `host-developer` | `dotnet test tests/Integration` | Done, reviewed |
| T-304 Screen. **Read:** `docs/ux/investigate.md`, `docs/ux/guidelines.md` | REC-020, REC-021 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done, reviewed |
| T-305 A recording with 1,000,000 messages | REC-020 | `qa-engineer` | QA report in this file | Done, reviewed |
| T-306 Docker image for Linux | REC-052 | `host-developer` | `docker compose build && tests/check-image.sh` | Done |
| T-307 A simpler Record screen. **Read:** `docs/ux/record.md` | REC-011 to REC-013 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done |

## QA report

A generated recording with 1,000,000 messages (121 MB), on 4 cores. To repeat it: `dotnet run -c Release --project tests/Load -- generate <data folder> examples/town-bakery/baseline.binpb 1000000`.

| Check | Result |
| --- | --- |
| Open the recording | 54 ms, then 3 ms |
| 100 rows at the start, in the middle and at the end | 2 to 27 ms |
| Time line with 200 parts | 16 to 47 ms |
| Search in the content of all messages | 2.5 to 3.4 s, the first matches after 0.05 s |
| Search for a time | 0.04 s |
| Memory of the program after all searches | 138 MB |
| The screen in a browser with the real program and this recording | Open, choose a message, filter by a click on a value, select a time by dragging, clear, scroll. No error |
| Docker image: `tests/check-image.sh` | It answers, has no root rights, and keeps its data when the container is replaced |
| Stop the container during a recording from a broker on the host, and replace it | The recording is complete and can be opened |
| Rename the recording while its screen is open | Works, and the screen continues |
| The Record screen in a browser with the real program and RabbitMQ | Choose, add a condition, record, stop, open the recording. 111 messages stored and 112 rejected by the condition. No error |
| Independent review of the core, storage and API | 9 findings, 1 of them blocking. All are fixed, most of them with a test |

Not checked: Firefox and Safari, a screen reader, and windows that are narrower than 1280 pixels.
