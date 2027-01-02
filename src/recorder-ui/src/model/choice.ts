import type { Address, AddressPart, Icd, IcdMessage, Plan } from '../api/types';
import { texts } from '../texts';

/** What the user chose to record. Addresses and filters stay when a message is not chosen. */
export interface Choice {
  chosen: ReadonlySet<string>;
  addresses: Readonly<Record<string, Address>>;
  filters: Readonly<Record<string, string>>;
  other: readonly Address[];
  includeReplayed?: boolean;
}

export const emptyChoice: Choice = { chosen: new Set(), addresses: {}, filters: {}, other: [] };

export type CheckState = boolean | 'mixed';

export function groupState(members: IcdMessage[], chosen: ReadonlySet<string>): CheckState {
  const count = members.filter((m) => chosen.has(m.typeName)).length;
  return count === 0 ? false : count === members.length ? true : 'mixed';
}

/** Chooses all of them, or none if all are chosen already. */
export function toggleMessages(choice: Choice, members: IcdMessage[]): Choice {
  const add = groupState(members, choice.chosen) !== true;
  const chosen = new Set(choice.chosen);
  for (const { typeName } of members) {
    if (add) chosen.add(typeName);
    else chosen.delete(typeName);
  }
  return { ...choice, chosen };
}

const ofTypes = <T>(record: Readonly<Record<string, T>>, types: ReadonlySet<string>): Record<string, T> =>
  Object.fromEntries(Object.entries(record).filter(([type]) => types.has(type)));

/** Without what the ICD does not have. */
export function prune(choice: Choice, icd: Icd): Choice {
  const known = new Set(icd.messages.map((m) => m.typeName));
  return {
    chosen: new Set([...choice.chosen].filter((type) => known.has(type))),
    addresses: ofTypes(choice.addresses, known),
    filters: ofTypes(choice.filters, known),
    other: choice.other,
    ...(choice.includeReplayed && { includeReplayed: true }),
  };
}

export const chosenMessages = (icd: Icd | null, choice: Choice): IcdMessage[] =>
  icd?.messages.filter((m) => choice.chosen.has(m.typeName)) ?? [];

export const filterOf = (choice: Choice, typeName: string): string | null =>
  choice.filters[typeName]?.trim() ? choice.filters[typeName] : null;

export function toPlan(icd: Icd | null, choice: Choice): Plan {
  return {
    messages: chosenMessages(icd, choice).map(({ typeName }) => ({
      typeName,
      address: choice.addresses[typeName] ?? null,
      filter: filterOf(choice, typeName),
    })),
    otherAddresses: [...choice.other],
    ...(choice.includeReplayed && { includeReplayed: true }),
  };
}

export function fromPlan(plan: Plan, icd: Icd | null): Choice {
  const choice: Choice = {
    chosen: new Set(plan.messages.map((m) => m.typeName)),
    addresses: Object.fromEntries(plan.messages.flatMap((m) => (m.address ? [[m.typeName, m.address]] : []))),
    filters: Object.fromEntries(plan.messages.flatMap((m) => (m.filter ? [[m.typeName, m.filter]] : []))),
    other: plan.otherAddresses,
    ...(plan.includeReplayed && { includeReplayed: true }),
  };
  return icd ? prune(choice, icd) : choice;
}

export const addressOf = (choice: Choice, message: IcdMessage): Address | null =>
  choice.addresses[message.typeName] ?? message.address;

export function needsAddress(choice: Choice, message: IcdMessage, parts: AddressPart[]): boolean {
  const address = addressOf(choice, message);
  return !address || parts.some((part) => part.required && !address.parts[part.name]);
}

/** Why a recording cannot start, or null. */
export function startBlocker(
  icd: Icd | null,
  hasConnection: boolean,
  choice: Choice,
  parts: AddressPart[],
  wrongFilters: ReadonlySet<string>,
): string | null {
  if (!icd) return texts.issues['icd-missing'];
  if (!hasConnection) return texts.noConnection;
  const chosen = chosenMessages(icd, choice);
  if (chosen.length === 0 && choice.other.length === 0) return texts.issues['plan-empty'];
  const unaddressed = chosen.find((m) => needsAddress(choice, m, parts));
  if (unaddressed) return texts.needsAddressReason(unaddressed.name);
  const wrong = chosen.find((m) => wrongFilters.has(m.typeName) && filterOf(choice, m.typeName) !== null);
  return wrong ? texts.wrongFilterReason(wrong.name) : null;
}
