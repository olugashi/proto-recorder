import type { Icd, IcdField, IcdMessage } from '../api/types';

export type ValueKind = 'number' | 'text' | 'yesNo' | 'enum';

export interface FieldInfo {
  path: string;
  kind: ValueKind;
  unit: string | null;
  /** The names of an enum. */
  values: string[];
}

const maxDepth = 6;
const maxFields = 2000;

function valueKind(field: IcdField): ValueKind {
  if (field.kind === 'Enum') return 'enum';
  if (field.kind === 'Bool') return 'yesNo';
  return ['String', 'Bytes', 'Message', 'Group'].includes(field.kind) ? 'text' : 'number';
}

/** The simple values that the types have, by the path that a filter and a column use. */
export function fieldPaths(icd: Icd, typeNames: string[]): FieldInfo[] {
  const found = new Map<string, FieldInfo>();
  const add = (typeName: string, prefix: string, outer: string[]) => {
    for (const field of icd.types[typeName]?.fields ?? []) {
      // The keys of a map are not known in advance.
      if (field.map || found.size >= maxFields) continue;
      const path = `${prefix}${field.name}${field.repeated ? '[0]' : ''}`;
      const inner = field.typeName && !field.typeName.startsWith('google.protobuf.') ? icd.types[field.typeName] : null;
      if (inner) {
        // A structure can contain itself.
        if (!outer.includes(inner.fullName) && outer.length < maxDepth)
          add(inner.fullName, `${path}.`, [...outer, inner.fullName]);
      } else if (!found.has(path)) {
        found.set(path, {
          path,
          kind: valueKind(field),
          unit: field.unit,
          values: icd.enums[field.typeName ?? '']?.values.map((v) => v.name) ?? [],
        });
      }
    }
  };
  for (const typeName of typeNames) add(typeName, '', [typeName]);
  return [...found.values()];
}

const unique = (values: string[]) => [...new Set(values.filter(Boolean))];

export const addressParts = (messages: IcdMessage[]) =>
  unique(messages.flatMap((m) => Object.keys(m.address?.parts ?? {})));
export const senders = (messages: IcdMessage[]) => unique(messages.map((m) => m.sender));
export const receivers = (messages: IcdMessage[]) => unique(messages.map((m) => m.receiver));

/** The field of a path, also of another element of a list. */
export const fieldOf = (fields: FieldInfo[], path: string) =>
  fields.find((f) => f.path === path.replace(/\[\d+\]/g, '[0]'));
