import type { Icd, IcdField } from '../api/types';
import { joinName } from './condition';
import type { TreeRow } from './fields';

export type ValueRow = TreeRow & {
  name: string;
  /** Null if a filter cannot name the value. */
  path: string | null;
  /** Given for a simple value. */
  value?: string | number | boolean | null;
  /** The number of elements of a list. */
  count?: number;
  unit: string | null;
  description: string;
  enumDescription?: string;
};

/** A larger list is closed at first. */
const openLimit = 50;
/** More elements of one list are not shown. */
export const childLimit = 500;

const isObject = (value: unknown): value is object => typeof value === 'object' && value !== null;

/**
 * The visible rows of the values of a message, its properties or its address. `base` is the name in front of the keys,
 * and `toggled` are the rows that the user opened or closed.
 */
export function valueRows(
  icd: Icd | null,
  typeName: string | null,
  root: object,
  base: string,
  toggled: ReadonlySet<string>,
): ValueRow[] {
  const rows: ValueRow[] = [];
  const add = (
    value: object,
    type: string | null,
    path: string | null,
    listField: IcdField | undefined,
    level: number,
    parentId: string | null,
  ) => {
    const list = Array.isArray(value);
    const fields = type ? icd?.types[type]?.fields : undefined;
    const entries = Object.entries(value).slice(0, childLimit);
    entries.forEach(([key, child], index) => {
      // The entries of a list or of a map have the field of the list.
      const field = listField ?? fields?.find((f) => f.name === key);
      const id = `${parentId ?? ''}/${key}`;
      const row: ValueRow = {
        id,
        level,
        parentId,
        posInSet: index + 1,
        setSize: entries.length,
        name: list ? `[${key}]` : key,
        path: path === null ? null : list ? `${path}[${key}]` : joinName(path, key),
        unit: field?.unit ?? null,
        description: field?.description ?? '',
      };
      rows.push(row);
      if (!isObject(child)) {
        row.value = child as ValueRow['value'];
        row.enumDescription = icd?.enums[field?.typeName ?? '']?.values.find((v) => v.name === child)?.description;
        return;
      }
      const size = Object.keys(child).length;
      if (Array.isArray(child)) row.count = size;
      row.expanded = size > 0 ? (size <= openLimit) !== toggled.has(id) : undefined;
      if (!row.expanded) return;
      const collection = !listField && !!field && (field.repeated || field.map);
      // The values of a map have the type of the second field of its entry.
      const inner = field?.map ? icd?.types[field.typeName ?? '']?.fields.find((f) => f.number === 2) : field;
      add(child, collection ? null : (inner?.typeName ?? null), row.path, collection ? inner : undefined, level + 1, id);
    });
  };
  add(root, typeName, base, undefined, 1, null);
  return rows;
}

/** The value of a column as text. */
export function valueText(value: unknown): string {
  if (value === null || value === undefined) return '';
  return isObject(value) ? JSON.stringify(value) : String(value);
}
