# proto-recorder

Records the Protocol Buffers messages of a system, and sends them back to investigate what happened.

> **Status: design.** The requirements and decisions are accepted. There is no code yet.

It is the third tool of a family:

| Tool | Purpose |
| --- | --- |
| [proto-icd](https://github.com/olugashi/proto-icd) | Define the messages |
| [proto-monitor](https://github.com/olugashi/proto-monitor) | Watch the live traffic |
| **proto-recorder** | Record the traffic, search it, replay it and send single messages |

## What it will do

1. **Load the ICD** that proto-icd created.
2. **Record** the messages that the user chooses.
3. **Search** a recording, with filters at every level.
4. **Replay** all or a part of a recording, with its original timing or another speed.
5. **Send** one message that the user fills in.

The first version uses RabbitMQ. Another kind of transport is one new project, without a change to the rest.

## Documentation

- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [Decisions](docs/decisions/README.md)
- [Roadmap](docs/roadmap.md)
- [Development process, agents and models](docs/development-process.md)
- [UX guidelines](docs/ux/guidelines.md)
