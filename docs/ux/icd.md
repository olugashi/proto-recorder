# ICD screen

**Requirement:** REC-001. The first screen of the program until recording exists.

## API

`GET /api/icd` returns the ICD, or 204 if none is loaded. `PUT /api/icd?name=&version=` has the file as its body. It returns the new ICD, or an issue with the status 422 or 409:

```ts
interface Icd { name: string; version: string; messages: IcdMessage[]; types: Record<string, IcdType>; enums: Record<string, IcdEnum> }
interface IcdMessage { typeName: string; name: string; module: string; sender: string; receiver: string; rateHz: number | null; address: { parts: Record<string, string> } | null }
interface IcdType { fullName: string; description: string; fields: IcdField[] }
interface IcdField { number: number; name: string; kind: string; typeName: string | null; repeated: boolean; map: boolean; optional: boolean; oneOf: string | null; description: string; unit: string | null; min: number | null; max: number | null }
interface IcdEnum { fullName: string; description: string; values: { number: number; name: string; description: string }[] }
interface Issue { code: string; parameters: Record<string, string> }
```

`kind` is one of `Double Float Int32 Int64 UInt32 UInt64 SInt32 SInt64 Fixed32 Fixed64 SFixed32 SFixed64 Bool String Bytes Enum Message`. A map has a `typeName` whose type has the fields 1 (key) and 2 (value). A structure can contain itself.

## Layout

- **Header:** "Proto Recorder", the name and version of the ICD, the button "Load ICD…", and the button for light or dark colours.
- **Left, 380 px:** search box, then the messages in groups by module. A group can be collapsed, and shows its count. Each row shows the name, and below it `sender → receiver`.
- **Right:** the selected message: name, description, sender, receiver, rate, each part of the address with its name (`_` shown as a space, first letter in capitals), and the fields as a tree.
- **Field in the tree:** name, type in plain words (`number`, `text`, `yes/no`, `bytes`, the enum or structure name; `list of …`; `map of … to …`), unit and range such as `°C, 0 … 350`, "optional" for a simple type that can be missing, "one of <group>", and the description. A structure opens to its fields, and an enum to its values.

## Actions

- **Load ICD…** opens a file dialog for `.nupkg` and `.binpb`. A file can also be dropped anywhere on the window.
- A `.nupkg` first asks: "This package contains code, and loading it runs the code. Load it only if you trust its source." Buttons: "Load" and "Cancel". A `.binpb` needs no question.
- On the issue `icd-identity-required`, a dialog asks for "Name" and "Version" (both required) and sends the same file again.
- **Search** finds a part of the name, module, sender, receiver, or any address part, without regard to upper and lower case.

## States

| State | Shown |
| --- | --- |
| Loading | A progress line under the header |
| No ICD | "No ICD is loaded." "Export the project to C# in proto-icd and build it, or use the file baseline.binpb of the project." and the button "Load ICD…" |
| No selection | "Choose a message to see its fields." |
| Search without a result | "No message matches the search." and the button "Clear search" |
| Loading failed | The error, with a button to close it. The current ICD stays on the screen |
| Server not reachable | "The program does not answer. Start it again, then try again." and the button "Try again" |

## Errors

| Code | Text |
| --- | --- |
| `icd-file-invalid` | This file is not an ICD. Choose the .nupkg file of an exported project, or baseline.binpb. |
| `icd-package-invalid` | The package cannot be loaded: {reason} |
| `icd-protobuf-too-new` | The package needs Google.Protobuf {needed}, but this program contains {available}. Build the package with an older version. |
| `icd-syntax-unsupported` | {file} does not use proto3. Only proto3 is supported. |
| `icd-without-messages` | The ICD contains only structures. In proto-icd, mark at least one item as a message. |
| `icd-not-stored` | The ICD cannot be saved, so the current one stays: {reason} |
| `icd-in-use` | The ICD cannot be replaced during a recording or a replay. Stop it first. |

## Keyboard

The messages are one list: arrow keys move, Home and End jump, and the selection follows. In the field tree, the right arrow opens and the left arrow closes. Escape in the search box clears it.
