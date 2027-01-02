# Connections, Record and Recordings

**Requirements:** REC-010 to REC-015. The types `Icd`, `IcdMessage` and `Issue` are in [icd.md](icd.md).

## Navigation

The header has the tabs **ICD**, **Record** and **Recordings**, and the button "Connections…". While a recording runs, the header shows on every screen a red dot, "Recording" and the duration. It opens Record. The URL hash (`#/icd`, `#/record`, `#/recordings`) keeps the screen after a reload.

## API

An issue is returned with the status 404, 409 or 422. Times are ISO 8601 texts.

```ts
interface Address { parts: Record<string, string> }
interface Transport { kind: string; name: string; settings: Setting[]; addressParts: AddressPart[]; features: string[] /* 'ReadsAddresses': from a file */ }
interface Setting { name: string; label: string; type: 'Text' | 'Number' | 'Secret' | 'YesNo'; required: boolean; default: string }
interface AddressPart { name: string; label: string; required: boolean; hint: string }
interface Connection { id: string; name: string; kind: string; allowSending: boolean; settings: Record<string, string>; storedSecrets: string[]; addresses: Record<string, Address> | null /* from a file, by full name */ }
// secrets: only passwords that the user typed. null removes one. A YesNo setting is 'true' or 'false'.
interface ConnectionInput { name: string; kind: string; allowSending: boolean; settings: Record<string, string>; secrets: Record<string, string | null> }
interface Plan { messages: PlannedMessage[]; otherAddresses: Address[] }
interface PlannedMessage { typeName: string; address: Address | null; filter: string | null } // address: only if the user entered one
interface SavedPlan { name: string; plan: Plan }
interface RecorderStatus {
  state: 'Stopped' | 'Recording' | 'Stopping'; id: string | null; name: string; plan: Plan | null; started: string; duration: string /* "00:01:02.123", or "1.02:03:04" with days */;
  connected: boolean; fileSize: number; messages: number; rejected: number; types: TypeCount[];
  gapCount: number; gaps: Gap[]; waitingFor: Address[]; problem: Issue | null }
interface TypeCount { typeName: string | null /* not recognized */; messages: number; bytes: number; rejected: number; rate: number }
interface Gap { time: string; from: string; kind: 'Disconnected' | 'Overload' | 'AddressAppeared'; lost: number /* 0: not known */; reason: string }
interface Recording { id: string; name: string; description: string; connection: string; transportKind: string; icdName: string; icdVersion: string;
  started: string; ended: string; messages: number; gaps: number; fileSize: number; completed: boolean; problem: Issue | null; damaged: boolean }
```

| Request | Answer |
| --- | --- |
| `GET /api/transports` | `Transport[]` |
| `GET /api/connections` | `Connection[]` |
| `POST /api/connections`, `PUT /api/connections/{id}` with `ConnectionInput` | `Connection` |
| `DELETE /api/connections/{id}` | 204 |
| `PUT /api/connections/{id}/addresses` with a configuration file as body | `Connection`, or the issue `addresses-invalid` with the reason |
| `POST /api/connections/test?id=` with `ConnectionInput`. `id` only for a stored connection | 204 if it works |
| `GET /api/plans`, `PUT /api/plans` with `SavedPlan`, `DELETE /api/plans?name=` | `SavedPlan[]`, 204, 200 |
| `POST /api/filters/check` with `{ typeName, text }` | 204 if it is valid |
| `GET /api/recorder` | `RecorderStatus`. `id` is null if nothing was recorded since the start of the program |
| `POST /api/recorder/start` with `{ name, connectionId, plan }` | `RecorderStatus` |
| `POST /api/recorder/stop` | `RecorderStatus`, after everything is stored |
| `GET /api/recordings` | `Recording[]`, newest first |
| `PATCH /api/recordings/{id}` with `{ name, description }`, `DELETE /api/recordings/{id}` | 204 |
| `GET /api/recordings/{id}/file` | The file, as a download |
| `POST /api/recordings` with the file as body | `Recording` |

## Connections (dialog)

- Left: the list and "New connection". Right: the form. Without a connection, the form of a new one is open.
- Form: name, kind (only shown if there is more than one transport), one input for each setting of the transport with its default, the switch "Allow sending" with the text "Needed for replay. Recording does not need it.", and the buttons "Test connection", "Save" and "Delete…".
- A stored password is shown as an empty input with the text "Stored. Type to replace it." and a button "Remove password".
- The result of the test is shown next to its button: "The connection works.", or the error.
- Delete asks: "Delete the connection {name}?"

## Record

One column, at most 960 px wide. The main task is: choose messages, press "Start recording".

**Without an ICD:** the same empty state as the ICD screen, with the button "Load ICD…".

**Before the start**

- Title "Choose the messages to record", the button "Choose all" or "Choose none" (for the messages that the search shows), and the menu "Saved choices": "Save choice…" (asks for a name), the saved choices, and a delete button for each.
- The search of the ICD screen, and the messages in groups by module, each with a checkbox. The checkbox of a module chooses all its messages that are visible in the search, and is half checked when only some are chosen. A row shows the name, and below it the address if it is known.
- A chosen message has the button "Only when…" at the end of its row. It opens the form field, operator and value of the filter bar. Each condition is a chip that can be changed and removed, then the button is "And…". "Write a filter as text" in the form is for everything else. The text is checked 400 ms after typing. An error is shown below it, with the text up to the position, and the wrong part underlined. The chips of a wrong filter are red.
- "Load addresses…" next to the title takes a configuration file (`.json`) into the chosen connection. It is hidden without a connection, or if the transport cannot read such a file. A line says how many messages have their address now, and which messages of the file are not in the ICD. An error says what is wrong in the file.
- Only a chosen message without a known address has a button for it: "Enter address…" with a warning sign, then the address.
- Below the list, one button: "Record messages that are not in the ICD…". The addresses that were added are listed above it, each with a delete button.
- At the bottom, always visible: "{n} of {m} messages chosen", "Name (optional)", and the button "Start recording". The connection is a select only if there are several. If there is one, its name is shown. If there is none, the button "Create a connection…" is in the place of the start.
- If something is missing, the start is disabled, and the reason is next to it: "Choose at least one message.", "{message} needs an address.", "The filter of {message} is not valid."

**During a recording,** the recording takes the place of the choice. Shown: the name, the button "Stop", the duration, messages, size, and rejected messages (only if a filter exists). Then a table with a row for each chosen message, also with 0 messages: name with its conditions, messages, per second, size, rejected. Messages that were not recognized have a row of their own if there are any. Below it "Also recorded: {addresses}" if there are any. The status is read every 500 ms.

- Not connected: warning "The connection is lost. The tool connects again by itself. Messages in the meantime are missing."
- `waitingFor`: "Not found yet, the tool keeps trying: {address}".
- Gaps: "{n} gaps. This recording is not complete." and the latest ones with time, reason, duration, and "at least {lost} messages" if it is known. The reasons are "connection lost", "too many messages" and "an address appeared, and its first messages may be missing".

**After the end:** the same table without the rate, a message "The recording is stored." or the problem, and the buttons "Open the recording" and "New recording". A new recording starts with the same choice.

## Recordings

- A table: name (description below it), start, duration, messages, size, ICD with version, connection. Marks: "Recording now", "Not completed" (the tool stopped unexpectedly; "Everything up to the last seconds is here"), "{n} gaps", "Damaged", and the problem.
- Actions of a row: "Edit…" (name and description), "Export", "Delete…". Not possible for the current recording. A damaged one can only be deleted. Delete asks: "Delete the recording {name}? This cannot be undone."
- "Import…" and dropping a file import one. The progress is shown.
- Empty: "There are no recordings yet." and the buttons "Record" and "Import…".

## Errors

| Code | Text |
| --- | --- |
| `connection-failed` | The connection does not work: {reason} |
| `connection-missing` | This connection does not exist any more. |
| `connection-name-required` | Enter a name. |
| `connection-name-used` | Another connection has the name {name}. |
| `setting-required` | Enter: {label} |
| `setting-not-a-number` | {label} must be a number. |
| `transport-missing` | This program does not support the kind of connection {kind}. |
| `icd-missing` | Load an ICD first. |
| `plan-empty` | Choose at least one message. |
| `plan-message-missing` | {message} is not in the current ICD. |
| `plan-address-required` | {message} needs an address. |
| `plan-other-address-required` | An address of the other traffic is not complete. |
| `plan-name-required` | Enter a name. |
| `filter-field-unknown` | The message has no field {field}. |
| `filter-invalid` | By `problem`: `quote-expected` The closing quote is missing. `character-unexpected` This character is not expected. `field-expected` Enter a field. `operator-expected` Enter one of == != > < >= <= ~=. `value-expected` Enter a value. `bracket-expected` The closing bracket is missing. `end-expected` Enter && or \|\| before the next condition. `too-long` The filter is too long. `too-deep` The filter has too many brackets. |
| `recording-running` | A recording is already running. |
| `recording-failed` | The recording ended because of an error: {reason} |
| `recording-not-stored` | The recording cannot be stored: {reason} |
| `disk-almost-full` | The recording stopped, because less than {reason} MB are free. Everything until then is stored. |
| `recording-missing` | This recording does not exist any more. |
| `recording-in-use` | This recording is still running. |
| `recording-name-required` | Enter a name. |
| `recording-damaged` | The recording is damaged: {reason} |
| `import-not-a-recording` | This file is not a recording. |
| `import-version-unknown` | The recording was made with a newer version of this program. |
| `import-damaged` | The recording is damaged. |
