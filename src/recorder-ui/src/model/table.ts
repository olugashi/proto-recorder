import type { Icd, TypeCount } from '../api/types';
import { texts } from '../texts';

export type TableRow = TypeCount & { name: string };

/** A row for each chosen message, also without a message, then what else was recorded. */
export function tableRows(icd: Icd | null, counts: TypeCount[], chosen: string[]): TableRow[] {
  const nameOf = (typeName: string | null) =>
    typeName === null
      ? texts.notRecognized
      : (icd?.messages.find((m) => m.typeName === typeName)?.name ?? typeName);
  const others = counts.map((c) => c.typeName).filter((type) => type === null || !chosen.includes(type));
  return [...chosen, ...others].map((typeName) => {
    const count = counts.find((c) => c.typeName === typeName);
    return { messages: 0, bytes: 0, rejected: 0, rate: 0, ...count, typeName, name: nameOf(typeName) };
  });
}
