# proto-recorder: instructions for AI agents

proto-recorder records the Protocol Buffers messages of a system and sends them back. The messages are defined in an ICD from proto-icd.

## Team

The main session coordinates. It delegates to the agents in `.claude/agents/`, one task at a time.

| Agent | Model | Responsible for | May change |
| --- | --- | --- | --- |
| `planner` | Sonnet | Requirements, tasks and status | `docs/requirements.md`, `docs/roadmap.md`, `docs/planning/` |
| `software-architect` | Opus | Structure, contracts, patterns and dependencies | `docs/architecture.md`, `docs/decisions/`, interfaces in `src/Recorder.Core/Ports/`, `tests/Recorder.Architecture.Tests/`; refactoring in `src/` |
| `ux-designer` | Sonnet | Screens, flows and texts | `docs/ux/` |
| `core-developer` | Sonnet | Recording, replay, filters, ICD and codec | `src/Recorder.Core/`, `src/Recorder.Icd/`, their unit tests |
| `adapter-developer` | Sonnet | Transports and storage | `src/Recorder.Transports.*/`, `src/Recorder.Storage.*/`, their unit tests |
| `host-developer` | Sonnet | API, composition and packaging | `src/Recorder.Host/`, its unit tests, `build/`, `Dockerfile`, `.github/` |
| `ui-developer` | Sonnet | Web UI | `src/recorder-ui/` |
| `qa-engineer` | Sonnet | Contract, integration and end-to-end tests | `tests/Recorder.Contract.Tests/`, `tests/Integration/`, `tests/e2e/`, `examples/` |
| `reviewer` | Opus | Independent review | Nothing |

## Rules

1. Work only on a task that has an accepted requirement and acceptance criteria.
2. Stay inside your own paths. If another area must change, report it.
3. Never weaken, skip or delete a test to make it pass.
4. Never report a check as passed unless you ran it. Give the command and its result.
5. Never commit to the main branch. Never push, merge or publish without explicit human approval.
6. Never add confidential material: real ICDs, recorded traffic, internal names, addresses or passwords.
7. The program connects only to the brokers that the user configured. It makes no other network request.
8. Ask before adding a dependency. Its license must be compatible with Apache 2.0.
9. `Recorder.Core` and the UI never contain the name of a transport, such as RabbitMQ, exchange or routing key.
10. Write code, comments, documentation and commit messages in English.

## Use tokens carefully

Follow [the model policy](docs/development-process.md#models-and-tokens). In short:

- The model is set in the file of each agent. Do not override it, except to escalate as the policy describes.
- Give an agent the task ID and the exact files and sections to read. Do not paste their content, and do not tell it to read all documents.
- Do a change of a few lines yourself. Starting an agent costs more.
- Run only the tests of the changed project while working, with quiet output. Run everything once, before review.
- A report has at most 200 words, without copied code or logs.
