export interface Icd {
  name: string;
  version: string;
  messages: IcdMessage[];
  types: Record<string, IcdType>;
  enums: Record<string, IcdEnum>;
}

export interface IcdMessage {
  typeName: string;
  name: string;
  module: string;
  sender: string;
  receiver: string;
  rateHz: number | null;
  address: { parts: Record<string, string> } | null;
}

export interface IcdType {
  fullName: string;
  description: string;
  fields: IcdField[];
}

export interface IcdField {
  number: number;
  name: string;
  kind: string;
  typeName: string | null;
  repeated: boolean;
  map: boolean;
  optional: boolean;
  oneOf: string | null;
  description: string;
  unit: string | null;
  min: number | null;
  max: number | null;
}

export interface IcdEnum {
  fullName: string;
  description: string;
  values: { number: number; name: string; description: string }[];
}

export interface Issue {
  code: string;
  parameters: Record<string, string>;
}

export interface Address {
  parts: Record<string, string>;
}

export interface Transport {
  kind: string;
  name: string;
  settings: Setting[];
  addressParts: AddressPart[];
}

export interface Setting {
  name: string;
  label: string;
  type: 'Text' | 'Number' | 'Secret' | 'YesNo';
  required: boolean;
  default: string;
}

export interface AddressPart {
  name: string;
  label: string;
  required: boolean;
  hint: string;
}

export interface Connection {
  id: string;
  name: string;
  kind: string;
  allowSending: boolean;
  settings: Record<string, string>;
  storedSecrets: string[];
}

export interface ConnectionInput {
  name: string;
  kind: string;
  allowSending: boolean;
  settings: Record<string, string>;
  /** Only passwords that the user typed. Null removes one. */
  secrets: Record<string, string | null>;
}

export interface PlannedMessage {
  typeName: string;
  /** Only if the user entered one. */
  address: Address | null;
  filter: string | null;
}

export interface Plan {
  messages: PlannedMessage[];
  otherAddresses: Address[];
}

export interface SavedPlan {
  name: string;
  plan: Plan;
}

export interface TypeCount {
  /** Null for messages that were not recognized. */
  typeName: string | null;
  messages: number;
  bytes: number;
  rejected: number;
  rate: number;
}

export interface Gap {
  time: string;
  from: string;
  kind: 'Disconnected' | 'Overload' | 'AddressAppeared';
  /** Zero if not known. */
  lost: number;
  reason: string;
}

export interface RecorderStatus {
  state: 'Stopped' | 'Recording' | 'Stopping';
  id: string | null;
  name: string;
  /** What was chosen. */
  plan: Plan | null;
  started: string;
  duration: string;
  connected: boolean;
  fileSize: number;
  messages: number;
  rejected: number;
  types: TypeCount[];
  gapCount: number;
  gaps: Gap[];
  waitingFor: Address[];
  problem: Issue | null;
}

export interface Recording {
  id: string;
  name: string;
  description: string;
  connection: string;
  transportKind: string;
  icdName: string;
  icdVersion: string;
  started: string;
  ended: string;
  messages: number;
  gaps: number;
  fileSize: number;
  completed: boolean;
  problem: Issue | null;
  damaged: boolean;
}

export interface GapMark extends Gap {
  /** The gap is behind the message with this number. Zero: before the first. */
  afterMessage: number;
}

export interface OpenRecording {
  recording: Recording;
  icd: Icd;
  /** The type names that occur. */
  types: string[];
  gaps: GapMark[];
}

export interface SearchStatus {
  id: string;
  total: number;
  scanned: number;
  matches: number;
  done: boolean;
  problem: Issue | null;
}

export interface Row {
  index: number;
  number: number;
  time: string;
  typeName: string | null;
  address: Address;
  hint: string | null;
  size: number;
  damaged: boolean;
  unknownFields: boolean;
  /** One for each requested column. */
  values: unknown[];
}

export interface Rows {
  from: number;
  rows: Row[];
}

export interface Timeline {
  from: string;
  to: string;
  all: number[];
  matches: number[];
}

export interface MessageContent {
  number: number;
  time: string;
  typeName: string | null;
  address: Address;
  hint: string | null;
  size: number;
  properties: Record<string, unknown>;
  /** Null: not recognized. */
  content: Record<string, unknown> | null;
  unknown: { path: string; number: number; bytes: string }[];
  error: { code: 'Truncated' | 'Invalid' | 'InvalidText' | 'TooDeep'; position: number } | null;
  /** Base64, at most the first 65536 bytes. */
  body: string;
}

export interface SavedFilter {
  name: string;
  conditions: string[];
}
