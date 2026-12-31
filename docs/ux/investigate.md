# Investigate

**Requirements:** REC-020, REC-021. The types `Icd`, `Issue`, `Address`, `Recording` and `Gap` are in [icd.md](icd.md) and [record.md](record.md).

A recording is opened from the table of the screen Recordings, with a click on its name or the button "Open". The URL is `#/recordings/{id}`. A damaged recording and the current one cannot be opened.

## Filter language

A filter is a list of conditions that must all match. Each condition is a text in one language, and is shown as one chip. The fields of a message are used by their names. All other levels have names that start with `$`:

| Field | Meaning |
| --- | --- |
| `$module`, `$message` | Module, and name of the message in the ICD |
| `$sender`, `$receiver` | From the ICD |
| `$address.<part>` | A part of the address, by the name of the part |
| `$time` | Time of arrival, compared with a text such as `"2026-12-31T07:56:57.5Z"` |
| `$size` | Bytes of the content |
| `$property.<path>` | A property, such as `$property.headers.tenant` |
| `$hint` | The type that the sender wrote next to the message |
| `$recognized`, `$damaged` | `true` or `false` |

A key with other characters than letters, digits and `_` is written in brackets with quotes: `$property.headers["x-tenant"]`. A time without a zone is UTC.

Operators: `== != > < >= <= ~=` (contains), combined with `&& || !` and brackets. Several choices in one level are one condition: `$message == "OvenReading" || $message == "OvenAlarm"`.

The filter of a message on the screen Record uses the same language.

## API

```ts
interface OpenRecording { recording: Recording; icd: Icd; types: string[] /* type names that occur */; gaps: GapMark[] /* at most 1000 */ }
interface GapMark extends Gap { afterMessage: number } // the gap is behind the message with this number. 0: before the first
interface SearchStatus { id: string; total: number; scanned: number; matches: number; done: boolean; problem: Issue | null }
interface Rows { from: number; rows: Row[] }
interface Row { index: number; number: number; time: string; typeName: string | null; address: Address; hint: string | null; size: number;
  damaged: boolean; unknownFields: boolean; values: (unknown | null)[] /* one for each requested column */ }
interface Timeline { from: string; to: string; all: number[]; matches: number[] } // the same number of buckets with the same length
interface MessageContent { number: number; time: string; typeName: string | null; address: Address; hint: string | null; size: number;
  properties: Record<string, unknown>; content: Record<string, unknown> | null /* null: not recognized */;
  unknown: { path: string; number: number; bytes: string /* base64 */ }[]; error: { code: 'Truncated' | 'Invalid' | 'InvalidText' | 'TooDeep'; position: number } | null;
  body: string /* base64, at most the first 65536 bytes */ }
interface SavedFilter { name: string; conditions: string[] }
```

| Request | Answer |
| --- | --- |
| `GET /api/recordings/{id}` | `OpenRecording` |
| `POST /api/recordings/{id}/searches` with `{ conditions: string[] }` | `SearchStatus`. An empty list matches everything, and is done immediately |
| `GET /api/searches/{search}` | `SearchStatus`. The matches grow until `done` |
| `DELETE /api/searches/{search}` | 204. Stops it |
| `GET /api/searches/{search}/rows?from=0&count=100&column=temperature&column=dough.name` | `Rows`, at most 500. `from` is an index in the matches. Possible before the search is done |
| `GET /api/searches/{search}/timeline?buckets=200` | `Timeline` of the whole recording |
| `GET /api/searches/{search}/position?time=` | `{ index: number }` of the first match at or after the time |
| `GET /api/recordings/{id}/messages/{number}` | `MessageContent` |
| `POST /api/recordings/{id}/filter/check` with `{ text }` | 204, or the issue with `position` |
| `GET /api/filters`, `PUT /api/filters` with `SavedFilter`, `DELETE /api/filters?name=` | `SavedFilter[]`, 204, 200 |

A wrong condition refuses the search with the issue `filter-invalid`, `filter-field-unknown` or `filter-time-invalid` ("Enter a time such as \"2026-12-31T07:56:57Z\"."), and the parameters `condition` (index in the list) and `position`. A search that is not known any more gives 404 with `search-missing`: start it again without telling the user. A search can end with a `problem`: `recording-damaged` or `search-failed`, both with a `reason`. Then the matches are not complete, and this is shown.

## Simple first

A user who has never seen the program finds a message without help: open the recording, choose the message, click it. Nothing on the way needs a syntax, a name of a level or knowledge of Protocol Buffers.

- **Visible at the start:** the time line, one row with filters, the table and the content of the selected message. Nothing else.
- **On demand:** the text of a filter, the columns, saved filters, properties and bytes. They are one click away, and are not explained on the screen.
- One main way for each task. Words of the user's work, not of the program: "Message", "From", "To", "Time", "Value".
- No empty panels, no more than one line of help, and no dialog for something that can be done in place.

## Layout

- **Top:** a button back to "Recordings", the name of the recording, its ICD with version, start, duration, and the marks of the table of recordings.
- **Filter bar:** three buttons "Message", "Time" and "Value", then "More" and the chips, and "Clear all" if there is a chip. Right: "{matches} of {total} messages". While the search runs: a progress line and "so far".
- **Time line,** 72 px: a bar for each bucket, all messages in a pale colour and the matches in front of it in the main colour. Gaps are marked in the warning colour with their text as tooltip. Dragging selects a time and adds the conditions `$time >= …` and `$time <= …` as one chip "Time: … – …", which replaces an earlier one. A click without dragging scrolls the table to that time. The time line has a text alternative with the range and the counts, and the same is possible in "Add filter" with inputs for from and to.
- **Table,** the rest of the height: time with milliseconds in local time, message (not recognized: the hint or "Not in the ICD"), sender → receiver, and the chosen columns. Number and size can be added as columns. A marked line between two rows says "Gap: {reason}, {duration}". A damaged message has the mark "Damaged".
- **Right, 420 px,** resizable is not needed: the selected message, with its fields. "Properties" and "Bytes" are tabs behind it. While nothing is selected, the first message is selected.

## Filter bar

- **Message:** a list with checkboxes and a search, grouped by module. The messages that occur are first, the others are behind "Show all messages".
- **Time:** from and to. The same as dragging on the time line.
- **Value:** three inputs in one row: a field with a search (from the types that occur), an operator that fits its type in words ("is", "is not", "greater than", "contains"), and a value: a list for an enum and for yes or no, a number with its unit, or a text.
- **More:** a short menu with From (sender), To (receiver), Address, Property, Size, "Not in the ICD", "Damaged", then a line, "Write a filter as text", "Save these filters" and the saved filters.
- **Write a filter as text** opens an input below the bar, for users who know the language. Enter adds the condition. Names of fields and `$` names are suggested while typing, and after an operator the values of an enum. Arrow keys and Enter or Tab choose. Placeholder: `temperature > 200 && mode == "OVEN_MODE_BAKE"`. An error is shown like on the screen Record.
- **Chip:** a condition that has only one level is shown in words, such as "Message: OvenReading, OvenAlarm" or "Size > 100". Any other text is shown as it is. A click on a chip opens the place where it was made, with its values. A condition that is not simple opens as text. The cross removes it.
- Filters stay while the program is open.

## Table

- 1,000,000 rows and more: only the visible rows exist. Browsers limit the height of an element, so do not create an element with the height of all rows. The state is the index of the first visible row. The wheel and the keys change it by rows, and a scrollbar next to the table has a limited height and changes it in proportion.
- Rows are loaded in blocks of 100 and kept while the search is the same. A row that is not loaded yet shows its place. Requests for rows that are not visible any more are cancelled.
- The arrow keys move the selection, Page Up, Page Down, Home and End jump. The details follow the selection.
- **Columns:** at the start, the table shows only time, message, from → to. A small button "Columns" at the end of the header opens a list of the fields with a search. A column can be removed in its header. Units are in the header.

## Details

- Fields: a tree of the content with names, values and units from the ICD, enum names, and descriptions as tooltip. A field that the ICD does not contain is at the end, with number and bytes in hexadecimal.
- **Click to filter:** a click on a value opens a small menu: "Show only this value", "Hide this value", "Add as column". This is the shortest way to a filter, so the value looks clickable. The same for properties and address parts.
- Bytes: hexadecimal with the offset and the text next to it. The position of a decoding error is marked. If there are more than 65,536 bytes, the first ones are shown and this is said.
- Buttons "Previous" and "Next" and the arrow keys in the table change the message.

## States

| State | Shown |
| --- | --- |
| No match | "No message matches the filters." and the button "Clear all" |
| Empty recording | "This recording has no messages." |
| Not recognized | "This message is not in the ICD." The tab Bytes is open |
| `recording-missing`, `recording-in-use`, `recording-damaged` | The error, and a button back to the recordings |
