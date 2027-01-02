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
  features: string[];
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
  /** Every sent message gets a mark, and recordings leave it out. */
  markSent: boolean;
  settings: Record<string, string>;
  storedSecrets: string[];
  /** From a configuration file, by the full name of the message. They replace those of the ICD. */
  addresses: Record<string, Address> | null;
}

export interface ConnectionInput {
  name: string;
  kind: string;
  allowSending: boolean;
  markSent: boolean;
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
  /** Also records messages that this program sent. */
  includeReplayed?: boolean;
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
  /** Messages that were left out, because this program sent them. */
  replayed: number;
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

export interface ReplaySource {
  recordingId: string;
  conditions: string[];
  /** A single message. */
  number: number | null;
}

export interface ReplayGroup {
  /** Null: not in the ICD. */
  typeName: string | null;
  messages: number;
  first: string;
  last: string;
  /** The most frequent ones of `addressCount` different ones. */
  addresses: { address: Address; messages: number }[];
  addressCount: number;
}

export interface ReplaySummary {
  id: string;
  recordingId: string;
  recordingName: string;
  transportKind: string;
  types: ReplayGroup[];
}

export interface ReplayTiming {
  mode: 'Original' | 'Rate' | 'Fastest';
  factor: number;
  rate: number;
}

export interface Replacement {
  /** Null: all messages. */
  typeName: string | null;
  /** Only the parts that change. */
  address: Address;
}

export interface ReplayRequest {
  summaryId: string;
  connectionId: string;
  connectionName: string;
  connectionSettings: Record<string, string>;
  messages: number;
  includeUnrecognized: boolean;
  timing: ReplayTiming;
  replacements: Replacement[];
}

export interface SendCounts {
  accepted: number;
  noReceiver: number;
  refused: number;
  notConfirmed: number;
}

export interface SendFailure {
  typeName: string | null;
  address: Address;
  status: 'NoReceiver' | 'Refused' | 'NotConfirmed';
  reason: string;
  messages: number;
}

export interface ReplayStatus {
  state: 'Running' | 'Paused' | 'Stopping' | 'Ended';
  /** Null: nothing was replayed since the start of the program. */
  id: string | null;
  recordingId: string;
  recordingName: string;
  connection: string;
  started: string;
  planned: number;
  sent: number;
  next: string | null;
  nextIn: string;
  behind: string;
  late: number;
  counts: SendCounts;
  failures: SendFailure[];
  problem: Issue | null;
}

export interface SentEntry {
  id: string;
  started: string;
  ended: string | null;
  source: string;
  connection: string;
  planned: number;
  counts: SendCounts;
}
