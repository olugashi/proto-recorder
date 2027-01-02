# Addresses from a file

The user accepted REC-015 after milestone 4, together with removing the sender, the receiver and the rate: an ICD from proto-icd does not contain them any more.

| Task | Requirement | Agent | Done when | Status |
| --- | --- | --- | --- | --- |
| T-451 Read the file in the transport packages (0.3.0) | REC-015 | `adapter-developer` | `dotnet test tests/MessageTransport.Tests` | Done |
| T-452 Store the addresses with the connection, and use them to record | REC-015 | `core-developer`, `host-developer` | `dotnet test tests/Recorder.Core.Tests` and `tests/Integration` | Done |
| T-453 "Load addresses…" on the screen "Record" | REC-015 | `ui-developer` | `npm test` and `npm run build` in `src/recorder-ui` | Done |
| T-454 Remove sender, receiver and rate. Old recordings and a stored ICD still open | REC-011, REC-021 | `core-developer`, `ui-developer` | Tests with files of the old form in `tests/Recorder.Storage.Tests` and `tests/Integration` | Done |

A saved filter with `$sender` or `$receiver` is shown as not valid, and can be removed.
