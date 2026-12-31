import type { Icd, IcdField } from '../api/types';
import { texts } from '../texts';

const shortName = (fullName: string) => fullName.slice(fullName.lastIndexOf('.') + 1);

/** The type of one value, without "list of" or "map of". */
function valueType(field: IcdField): string {
  if (field.typeName) return shortName(field.typeName);
  if (field.kind === 'String') return texts.text;
  if (field.kind === 'Bool') return texts.yesNo;
  if (field.kind === 'Bytes') return texts.bytes;
  return texts.number;
}

/** The fields of the key and the value of a map. */
function mapEntry(icd: Icd, field: IcdField) {
  const fields = field.typeName ? (icd.types[field.typeName]?.fields ?? []) : [];
  return { key: fields.find((f) => f.number === 1), value: fields.find((f) => f.number === 2) };
}

export function typeText(icd: Icd, field: IcdField): string {
  if (field.map) {
    const { key, value } = mapEntry(icd, field);
    if (key && value) return texts.mapOf(valueType(key), valueType(value));
  }
  return field.repeated ? texts.listOf(valueType(field)) : valueType(field);
}

/** Unit and range, such as "°C, 0 … 350". Empty if the field has neither. */
export function rangeText({ unit, min, max }: IcdField): string {
  let range = '';
  if (min !== null && max !== null) range = texts.range(min, max);
  else if (min !== null) range = texts.atLeast(min);
  else if (max !== null) range = texts.atMost(max);
  return [unit, range].filter(Boolean).join(', ');
}

/** True for a simple type that can be missing. */
export const showsOptional = (field: IcdField) =>
  field.optional && !field.repeated && !field.oneOf && field.kind !== 'Message';

export interface TreeRow {
  id: string;
  level: number;
  posInSet: number;
  setSize: number;
  parentId: string | null;
  /** Undefined for a row without children. */
  expanded?: boolean;
}

export type FieldRow = TreeRow &
  ({ field: IcdField; value?: undefined } | { field?: undefined; value: Icd['enums'][string]['values'][number] });

/**
 * The visible rows of the field tree. Only the children of opened rows are visited, because a structure can contain
 * itself.
 */
export function fieldRows(icd: Icd, typeName: string, open: ReadonlySet<string>): FieldRow[] {
  const rows: FieldRow[] = [];
  const add = (fields: IcdField[], level: number, parentId: string | null) => {
    fields.forEach((field, index) => {
      const id = `${parentId ?? ''}/${field.number}`;
      // A map opens to the type of its values.
      const inner = field.map ? mapEntry(icd, field).value : field;
      const children = inner?.typeName ? icd.types[inner.typeName]?.fields : undefined;
      const values = inner?.typeName ? icd.enums[inner.typeName]?.values : undefined;
      const expandable = !!(children?.length || values?.length);
      const expanded = expandable ? open.has(id) : undefined;
      rows.push({ id, level, parentId, posInSet: index + 1, setSize: fields.length, expanded, field });
      if (!expanded) return;
      if (children) add(children, level + 1, id);
      else
        values!.forEach((value, i) =>
          rows.push({
            id: `${id}/=${value.name}`,
            level: level + 1,
            parentId: id,
            posInSet: i + 1,
            setSize: values!.length,
            value,
          }),
        );
    });
  };
  add(icd.types[typeName]?.fields ?? [], 1, null);
  return rows;
}
