# proto-recorder

Records the Protocol Buffers messages of a system, and sends them back to investigate what happened.

> **Status: early development.** Loading an ICD works. Recording, search, replay and sending follow, in the order of the [roadmap](docs/roadmap.md).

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

## Build and run

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js 22](https://nodejs.org/). Then run:

```sh
npm ci --prefix src/recorder-ui
npm run build --prefix src/recorder-ui
dotnet run --project src/Recorder.Host
```

Open <http://127.0.0.1:5010>, and load an ICD: the NuGet package of a project that proto-icd exported, or its file `baseline.binpb`. There is one in [`examples/town-bakery`](examples/town-bakery).

A NuGet package contains code, and loading it runs that code. Load only packages that you trust. `baseline.binpb` contains no code.

| Setting | Meaning |
| --- | --- |
| `--urls` | Address and port. Default: `http://127.0.0.1:5010`. The program has no login, so do not open it to a network that you do not trust |
| `--Hosts` | More host names that a browser may use for the program, separated by commas |
| `--DataFolder` | Folder for the ICD and later the recordings |

### Test

```sh
dotnet test proto-recorder.slnx
npm test --prefix src/recorder-ui
```

## Documentation

- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [Decisions](docs/decisions/README.md)
- [Roadmap](docs/roadmap.md)
- [Development process, agents and models](docs/development-process.md)
- [UX guidelines](docs/ux/guidelines.md)
