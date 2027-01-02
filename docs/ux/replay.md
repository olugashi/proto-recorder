# Replay

Requirements: REC-030 to REC-033. Read [guidelines.md](guidelines.md) first: simple first, and sending never looks like recording.

The main task: open a recording, filter it, press "Replay…", check the summary, press "Send {n} messages to {connection}".

## API

Times are ISO 8601 texts, durations are like `"00:01:02.1234567"`, or `"1.02:03:04"` with days. An issue is returned with the status 404, 409 or 422.

```ts
// Connection and ConnectionInput (docs/ux/record.md) also have: markSent: boolean  (true for a new connection)
// Plan also has: includeReplayed: boolean. RecorderStatus also has: replayed: number  (left out, because this program sent them)
interface ReplaySource { recordingId: string; conditions: string[]; number: number | null /* a single message */ }
interface ReplaySummary { id: string; recordingId: string; recordingName: string; transportKind: string; types: ReplayGroup[] }
// typeName null: not in the ICD. addresses: the 20 most frequent of addressCount different ones.
interface ReplayGroup { typeName: string | null; messages: number; first: string; last: string; addresses: { address: Address; messages: number }[]; addressCount: number }
interface ReplayTiming { mode: 'Original' | 'Rate' | 'Fastest'; factor: number /* Original, 0.1 to 100 */; rate: number /* Rate, per second, 0.01 to 100000 */ }
// connectionName, connectionSettings (Connection.settings) and messages are what the user confirmed. replacements: typeName null is for all messages; address.parts has only the parts that change.
interface ReplayRequest { summaryId: string; connectionId: string; connectionName: string; connectionSettings: Record<string, string>; messages: number; includeUnrecognized: boolean; timing: ReplayTiming; replacements: { typeName: string | null; address: Address }[] }
interface SendCounts { accepted: number; noReceiver: number; refused: number; notConfirmed: number }
interface ReplayStatus { state: 'Running' | 'Paused' | 'Stopping' | 'Ended'; id: string | null; recordingId: string; recordingName: string; connection: string; started: string;
  planned: number; sent: number; next: string | null /* type of the next message */; nextIn: string; behind: string; late: number; counts: SendCounts;
  failures: { typeName: string | null; address: Address; status: 'NoReceiver' | 'Refused' | 'NotConfirmed'; reason: string; messages: number }[]; problem: Issue | null }
interface SentEntry { id: string; started: string; ended: string | null; source: string; connection: string; planned: number; counts: SendCounts }
```

| Request | Answer |
| --- | --- |
| `POST /api/replay/summary` with `ReplaySource` | `ReplaySummary`, after up to some seconds. Nothing is sent |
| `POST /api/replay/start` with `ReplayRequest` | `ReplayStatus` |
| `GET /api/replay` | `ReplayStatus`. `id` is null if nothing was replayed since the start of the program |
| `POST /api/replay/pause`, `/continue`, `/next`, `/stop` | `ReplayStatus` |
| `GET /api/sent` | `SentEntry[]`, newest first |

## Start

- The investigate screen has the button "Replay…" at the right end of the line with the name of the recording. It takes all messages that match the current filters. It is disabled while the search runs, and without a match.
- The details of a message have the button "Replay this message…" on the properties tab, below the number and size.
- Both open the same dialog.

## Dialog "Replay"

While the summary is calculated, a progress bar is shown.

1. **What:** "{n} messages, {duration}" in large text. The duration is from the first to the last message that is included, divided by the speed. It is not shown for one message or for "As fast as possible", and for a fixed rate it is calculated. Below it a table: message, number, sent to (the final address, and "and {n} more" if there are several).
   - If there are messages that are not in the ICD, a checkbox: "Also send {n} messages that are not in the ICD". It is off. For a single message that is not in the ICD it is on, and not shown.
2. **Send to:** the connections of the same kind that allow sending, as a select, or as text if there is only one. If there is none: "No connection allows sending. Turn on "Allow sending" for a connection to a test system." and the button "Connections…", which opens the connections dialog above this one. The list is read again when it closes.
3. **Speed** (not for one message): a select with "As recorded", "Faster or slower", "Fixed rate", "As fast as possible". The second and third show one number input: "Times" (2) and "Messages per second" (10).
4. **"Other addresses…"**, a text button that opens this part: "For" (a select: "All messages", then each message type of the summary), and an input for each address part of the transport with the placeholder "As recorded". Empty means as recorded. "Add another" adds a line, and each line can be removed. The table in 1 shows the result at once.
5. Buttons: "Cancel", and the main button in the warning colour with a send icon: **"Send {n} messages to {connection}"**. This is the confirmation. If something is missing it is disabled, with the reason next to it.

An error of the server is shown above the buttons. On `replay-summary-missing` the summary is calculated again.

After the start, the dialog closes and the screen Replay opens.

## Screen Replay

A new tab "Replay" after "Recordings" (`#/replay`), one column like the Record screen. While a replay is not ended, the header shows on every screen a send icon in the warning colour, "Sending to {connection}", and the progress in percent, or "Paused". It opens this screen. It never looks like the red dot of a recording. The status is read every 500 ms while the state is not `Ended`.

- Title: the name of the recording, and below it "to {connection}". Right: "Pause" or "Continue", "Send next" (only while paused), "Stop". While `Stopping`, all are disabled.
- A progress bar, "{sent} of {planned} messages". If `nextIn` is more than 2 seconds: "Next: {message} in {time}". If `behind` is not zero: warning "{seconds} s behind the plan".
- Results as figures like on the Record screen: "Arrived" (accepted). Only if not zero: "Nobody receives" (noReceiver), "Refused", "Not known" (notConfirmed).
- `problem`: an alert with its text. For `replay-connection-lost`: "The connection broke, so the replay paused. Continue when the system is ready. {n} messages may not have arrived." with the count of notConfirmed. If the replay has ended: "The connection broke. {n} messages may not have arrived."
- Failures, only if there are any: a table with message, address, what happened, reason, number.
- At the end: "All {n} messages were sent." if all arrived, "The replay ended. {accepted} of {planned} messages arrived." or "Stopped after {sent} of {planned} messages.", and if `late` is not zero: "{late} messages left more than 10 ms later than planned." Button "Open the recording".
- Below, always: "Sent before", a table from `/api/sent`: time, recording, connection, messages (`{accepted} of {planned}` arrived; with the others if not zero). The current replay is not in it until it ends. An entry without an end: "The program stopped. At least {accepted} of {planned} arrived", because the counts are stored every 5 seconds. Empty: "Nothing was sent yet. Open a recording and press "Replay…"." with the button "Recordings".

## Record and connections

- Connection form: with "Allow sending" on, a second switch "Mark sent messages" with the text "Recordings leave out marked messages. Turn it off only if a receiver does not accept the mark." The help of "Allow sending" becomes: "Needed for replay. Turn it on only for a test system."
- Record screen: if a connection allows sending, a checkbox "Also record messages that this program sent" next to "Record messages that are not in the ICD…". During and after a recording, if `replayed` is not zero: "{n} messages were left out, because this program sent them."

## Errors

| Code | Text |
| --- | --- |
| `sending-not-allowed` | The connection {name} does not allow sending. |
| `connection-changed` | The connection {name} was changed. Stop this replay and start it again. |
| `replay-connection-lost` | See above |
| `replay-transport-differs` | This connection is of another kind than the recording. |
| `replay-running` | A replay is already running. Stop it first. |
| `replay-not-running` | The replay has ended. |
| `replay-summary-missing` | The messages have to be counted again. Check the summary, then send. |
| `replay-empty` | There is no message to send. |
| `replay-timing-invalid` | The speed must be between 0.1 and 100, and the rate between 0.01 and 100,000. |
| `replay-address-invalid` | The other addresses do not fit the messages of this replay. |
| `replay-failed` | The replay ended because of an error: {reason} |
| `history-not-stored` | The history cannot be stored, so nothing is sent: {reason} |
| `recording-in-use` | This recording is in use. Stop the recording or the replay first. |
