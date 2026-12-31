# Milestone 1: ICD

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-101 Define the catalog and the ports | REC-001 to REC-003 | `software-architect` | Architecture tests pass | Done, reviewed |
| T-102 Recognize messages | REC-002 | `core-developer` | `dotnet test tests/Recorder.Core.Tests` | Done, reviewed |
| T-103 Load an ICD (**hard**) | REC-001 | `core-developer` | `dotnet test tests/Recorder.Icd.Tests` | Done, reviewed |
| T-104 Decode messages (**hard**) | REC-003 | `core-developer` | The same, against generated classes | Done, reviewed |
| T-105 API and stored ICD | REC-001, REC-051 | `host-developer` | `dotnet test tests/Integration` | Done, reviewed |
| T-106 ICD screen. **Read:** `docs/ux/icd.md`, `docs/ux/guidelines.md` | REC-001 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done, reviewed |

The screen that shows the content of a message (REC-003) is part of milestone 3, because messages exist only after a recording.
