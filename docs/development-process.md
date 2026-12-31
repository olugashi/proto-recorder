# Development process

People decide what is built and what is merged. Agents do defined work between those two points.

```mermaid
flowchart LR
    R[Requirement<br>planner] --> H1{Human accepts}
    H1 --> A[Contracts<br>software-architect]
    H1 --> X[Screens<br>ux-designer]
    A --> T[Tasks<br>planner]
    X --> T
    T --> D[Code and unit tests<br>developers]
    D --> Q[QA<br>qa-engineer]
    Q -->|defect| D
    Q --> V[Review<br>reviewer]
    V -->|finding| D
    V --> H2{Human approves}
```

The architect works at two points: before the code, to define the interfaces and dependencies, and at the end of each milestone, to check the structure of the code. The reviewer checks every change, so that no one approves their own work.

A person must approve requirements, decisions, a change of the recording format, new dependencies, and every push, merge and release.

## Models and tokens

An error in the structure is expensive later, and a good contract makes the coding simple. So the strong model is used where one decision affects many files, and the medium one where a contract and tests already exist.

| Model | Effort | Used for |
| --- | --- | --- |
| Opus | High | `software-architect` |
| Opus | Medium | `reviewer` |
| Sonnet | Medium | All developers, `qa-engineer`, `ux-designer` |
| Sonnet | Low | `planner` |
| Haiku | Default | Searching the code, with the built-in `Explore` agent and `model: haiku` |

The main session only coordinates, so Sonnet is enough for it. Choose it with `/model`.

### Escalate

Start a task again with `model: opus` only if:

- the same test still fails after two attempts, or
- the task is marked **hard** in the plan. Expected: the codec, the timing of a replay, and connecting again without losing messages.

Give the new agent the failing test and what was tried, not the whole conversation. Return to the normal model for the next task.

### Save context

- One task is one agent. Continue the same agent for a correction, because it already knows the files. Start a new one for a new task.
- A task names the files and sections to read. The agent reads others only if it must.
- A task changes about ten files at most. Split a larger one.
- Contracts first. Then developers read an interface and not each other's code.
- Run agents in parallel only for tasks without shared files. It saves time, not tokens.
- The architect reviews a milestone, not each task. The architecture tests check the dependencies on every build for free.
- Skip the UX step for tasks without a screen, and the planner for one small defect.
- Quiet output: `dotnet test --nologo -v q`, `vitest run --reporter=dot`. Show only failures.

## Definition of done

- Every acceptance criterion has a result with evidence.
- All tests pass, including the architecture and contract tests.
- No blocking or important finding is open.
- The documentation matches the behaviour.
