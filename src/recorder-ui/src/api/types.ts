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
