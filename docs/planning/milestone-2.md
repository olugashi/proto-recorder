# Milestone 2: Record

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-201 Transport packages: receive and send (**hard**) | REC-012, REC-050 | `software-architect`, `adapter-developer` | `dotnet test tests/MessageTransport.Tests`, with a broker | In progress |
| T-202 Filter language | REC-013 | `core-developer` | `dotnet test tests/Recorder.Core.Tests`, with the results of proto-monitor | In progress |
| T-203 Recording service (**hard**) | REC-011 to REC-013 | `core-developer` | The same | In progress |
| T-204 Recording files | REC-012, REC-014 | `adapter-developer` | `dotnet test tests/Recorder.Storage.Tests` | In progress |
| T-205 Settings and API | REC-010 to REC-014 | `host-developer` | `dotnet test tests/Integration` | In progress |
| T-206 Screens. **Read:** `docs/ux/record.md`, `docs/ux/icd.md`, `docs/ux/guidelines.md` | REC-010 to REC-014 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | In progress |
| T-207 Load, crash and broker stop | REC-012 | `qa-engineer` | QA report in this file | In progress |
