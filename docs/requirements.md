# Requirements

All requirements are **Accepted**. Only a person can accept a new or changed one. IDs are never reused.

"Message" means a message that is sent on its own. "Structure" means a part of other messages. Both words have the meaning that proto-icd gives them.

## Milestone 1: ICD

### REC-001: Load an ICD

The user loads the ICD that proto-icd created, and can replace it without a restart.

- A NuGet package (`.nupkg`) that proto-icd exported can be loaded.
- The published definition of a project (`baseline.binpb`) can be loaded. It contains no code.
- The name and version of the ICD are always on the screen. `baseline.binpb` contains neither, so the user enters them.
- A file that is not a valid ICD is refused with the reason, and the current ICD stays.
- The ICD cannot be replaced during a recording or a replay.

### REC-002: Recognize messages

The tool finds the ICD message of each received message. The order is the same as in proto-monitor: the type that the sender wrote, the address in the ICD, the last part of the address.

- Each rule is tested, and also two messages with the same address.
- A message that is not recognized keeps its content and shows the reason.

### REC-003: Show content

The content of a message is shown with the names, units and enum values of the ICD.

- Every proto3 type is shown correctly: nested messages, lists, maps, `oneof`, `optional` and the standard Google types.
- Damaged content shows the reason and the bytes. It never stops a recording.
- A field that the ICD does not contain is shown with its number.

## Milestone 2: Record

### REC-010: Connections

The user defines named connections.

- The form shows the settings that the chosen kind of transport needs.
- "Test connection" says whether it works, or why not.
- A password is never returned to the browser, written to a log or saved in a recording.
- Each connection has the setting "Allow sending", which is off for a new connection.

### REC-011: Choose what to record

The user chooses messages from the tree of the ICD.

- A module or a single message can be chosen. A module shows when only some of its messages are chosen.
- The tree can be searched by name, module and address.
- "Other traffic" records messages that are not in the ICD, from addresses that the user adds.
- A chosen message that has no address, neither in the ICD nor from a file (REC-015), is marked, and the user can enter one.
- The choice can be saved with a name and used again.

### REC-012: Record

The user starts and stops a recording.

- The original bytes, the address, the properties and the time of arrival are stored.
- Recording takes no message away from the system, and changes nothing that another program created.
- The screen shows the duration, the count and rate for each message, and the size.
- If the connection breaks, the tool connects again, and the recording shows the gap.
- Messages are never lost silently. If the tool cannot keep up, the recording shows where and that it is not complete.
- After a crash, everything up to the last two seconds can be opened.
- Recording stops with a message before the disk is full.
- On the reference computer of the QA report, 5,000 messages per second of 1 KB are recorded for 10 minutes without a loss.

### REC-013: Filter while recording

The user can limit a recording with a filter, such as `temperature > 200`.

- The number of messages that the filter rejected is shown.
- A filter that is not valid prevents the start, and the error shows the position.
- A message that cannot be decoded is kept, because it can be the reason for the investigation.

### REC-014: Manage recordings

The user sees all recordings, with name, time, duration, count, size, and the name and version of the ICD.

- A recording can be renamed, described, exported to a file, imported and deleted.
- Deleting asks first, and names the recording.
- A recording contains its ICD. It can be opened later, or on another computer, after the ICD has changed.
- Opening a recording never runs code from it.

### REC-015: Addresses from a configuration file

An ICD can describe only the messages, and the configuration file of the system says where they are sent to. The user loads that file instead of typing each address.

- For RabbitMQ, the file is JSON. The exchange and the routing key of each message are in the list `Messages` of `RabbitMQComponentsDefinition`, by the full name of the message.
- The addresses are stored with the connection, and replace those of the ICD. An address that the user typed for a recording is stronger.
- Another file replaces all addresses of the connection. A file that is not valid is refused with the reason, and the addresses stay.
- Messages of the file that are not in the ICD are listed.
- Nothing else of the file is stored, shown or logged, especially not its password.
- The recording contains the addresses that were used, so that the address filter offers them.

## Milestone 3: Search

### REC-020: Browse a recording

The user sees the messages as a table and on a time line.

- A recording with 1,000,000 messages opens in 2 seconds and scrolls without waiting.
- The user chooses fields of the content as columns.
- A selected message shows its fields, properties and bytes.

### REC-021: Filters at every level

The user combines these levels. All levels work in the same way for recording, search and replay.

| Level | Examples |
| --- | --- |
| Module and message | Only `oven`, only `OvenReading` |
| Address | The parts that the transport has |
| Time | From, to, or a part of the time line |
| Property | A header, the size, not in the ICD, damaged |
| Content | `dough.weight > 500 && mode == "OVEN_MODE_BAKE"` |

- The user builds a filter from lists and fields, without learning a syntax. The same filter can also be typed as text.
- The text has the same syntax and the same results as in proto-monitor.
- Fields and enum values are suggested from the ICD.
- Active filters are always visible, and each can be removed on its own.
- The number of matching messages is shown.
- A filter can be saved with a name.
- An error shows the position and how to correct it.

## Milestone 4: Replay

### REC-030: Choose what to replay

The user replays a whole recording, the result of a filter, or single rows.

- Before the start, a summary shows the number of messages for each message type, the duration, the connection and the addresses.
- Messages that are not in the ICD are not included until the user includes them.

### REC-031: Control a replay

- Timing: the original intervals, a factor from 0.1 to 100, a fixed rate, or as fast as possible.
- The user can start, pause, continue, stop, and send only the next message.
- The bytes and the order are the same as in the recording.
- With the original intervals and at most 1,000 messages per second, 99% of the messages are sent within 10 ms of their planned time on the reference computer. If a replay falls behind, the screen says by how much.
- The screen shows the progress, and the messages that could not be sent with the reason.

### REC-032: Protect the real system

- Nothing can be sent over a connection that does not have "Allow sending". The server checks this, not only the screen.
- Before each replay, the user confirms the name of the connection and the number of messages.
- Each sent message has a mark. A recording does not include marked messages, unless the user wants them.
- The mark can be turned off for a connection, for receivers that do not accept it.
- Only one replay runs at a time. If the connection breaks, the replay pauses and does not continue by itself.
- Every replay and every sent message is written to a history with its time, connection and count.

### REC-033: Change the destination

The user can replay to other addresses than those in the recording.

- A replacement can apply to all messages or to one message type.
- The summary shows the final addresses.

## Milestone 5: Send

### REC-040: Send one message

The user chooses a message of the ICD, fills in a form and sends it.

- The form has a suitable input for each type, and supports structures, lists, maps and `oneof`.
- Units are shown. A value outside the range of the ICD gives a warning, and can be sent on purpose.
- The address comes from the ICD and can be changed.
- The rules of REC-032 apply.
- The result shows whether the message was accepted, or that no one receives this address.

### REC-041: Send a changed copy

The user opens a recorded message in the form, changes it and sends it. The recording does not change.

- A field that the ICD does not contain is kept.

### REC-042: Saved messages

The user saves a filled form with a name, and can send it again.

- If a newer ICD no longer fits, the fields that are affected are shown.

## All milestones

### REC-050: More kinds of transport

A developer adds a transport as one new project and one line that registers it.

- Core, API and UI do not change. An architecture test checks that they contain no name of a transport.
- Every transport passes the same contract tests.
- A transport can say what it does not support, such as a confirmation, and the screen shows it.

### REC-051: Offline

The program works in a closed network. The only connections are those that the user defined.

### REC-052: Docker image for Linux

The program is delivered as one Linux image. It needs nothing else on the computer except Docker.

- One command starts it, and the UI is at `http://localhost:5010`.
- The ICD, the settings and the recordings stay when the container is replaced.
- Stopping the container ends a running recording properly.
- The program in the container has no root rights, and at first only the same computer can open it.
- The image can be moved to a closed network as a file.

### REC-053: Programs for Windows and Linux

The user installs the program on Windows with one setup file, or unpacks one file on Linux (x64). Neither needs Docker, .NET, administrator rights or a network.

- The program opens the browser, and accepts connections only from the same computer.
- A second start opens the program that already runs.
- The ICD, the settings and the recordings are in a folder of the user. An update or removing the program does not touch them.
- Closing the window of the program on Windows ends a running recording properly.
- CI installs the setup file on Windows, and starts the Linux version in an empty container without a network.
