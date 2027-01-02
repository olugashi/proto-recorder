# Roadmap

Each milestone ends with a check that anyone can repeat. There are no dates. Tasks are written when the requirements of the milestone are accepted.

| Milestone | Requirements | Done when |
| --- | --- | --- |
| 1. ICD | REC-001 to REC-003, REC-051 | An ICD is loaded in the UI, and the codec agrees with generated classes for every type |
| 2. Record | REC-010 to REC-015, REC-050 | Chosen messages are recorded from a real RabbitMQ, and the file opens on another computer |
| 3. Search | REC-020, REC-021, REC-052, REC-053 | A user finds one message among a million with filters at every level, in the Docker image |
| 4. Replay | REC-030 to REC-033 | A recorded replay is identical to the original in bytes and order |
| 5. Send | REC-040 to REC-042 | A user sends a message without knowing Protocol Buffers |

Order inside a milestone: contracts by the architect, then core, adapters and UI in parallel, then QA and review.

Later, only if needed: another transport, changing a time stamp inside messages during a replay, comparing two recordings.
