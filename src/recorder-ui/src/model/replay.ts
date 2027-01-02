import type { Address, Replacement, ReplayGroup, ReplayTiming } from '../api/types';

export type Speed = 'recorded' | 'scaled' | 'rate' | 'fastest';

/** A line of "Other addresses". An empty part means as recorded. */
export interface AddressLine {
  typeName: string | null;
  parts: Record<string, string>;
}

export const includedGroups = (groups: ReplayGroup[], includeUnrecognized: boolean) =>
  groups.filter((g) => g.typeName !== null || includeUnrecognized);

export const countMessages = (groups: ReplayGroup[]) => groups.reduce((sum, g) => sum + g.messages, 0);

/** Null if the number that the speed needs is not a positive number. The server checks the range. */
export function timingOf(speed: Speed, factor: string, rate: string): ReplayTiming | null {
  const timing: ReplayTiming = { mode: 'Original', factor: 1, rate: 1 };
  if (speed === 'fastest') return { ...timing, mode: 'Fastest' };
  if (speed === 'recorded') return timing;
  const value = Number(speed === 'scaled' ? factor : rate);
  if (!(value > 0 && Number.isFinite(value))) return null;
  return speed === 'scaled' ? { ...timing, factor: value } : { ...timing, mode: 'Rate', rate: value };
}

/** From the first to the last message in seconds, or null if there is nothing to tell. */
export function plannedSeconds(groups: ReplayGroup[], timing: ReplayTiming): number | null {
  const count = countMessages(groups);
  if (count < 2 || timing.mode === 'Fastest') return null;
  if (timing.mode === 'Rate') return (count - 1) / timing.rate;
  const first = Math.min(...groups.map((g) => Date.parse(g.first)));
  const last = Math.max(...groups.map((g) => Date.parse(g.last)));
  return (last - first) / 1000 / timing.factor;
}

export const toReplacements = (lines: AddressLine[]): Replacement[] =>
  lines.flatMap(({ typeName, parts }) => {
    const changed = Object.entries(parts).filter(([, value]) => value !== '');
    return changed.length > 0 ? [{ typeName, address: { parts: Object.fromEntries(changed) } }] : [];
  });

/**
 * Where the messages of a group go, for the summary: the first address, and how many more there are. The replacements for
 * all messages come first, so that one for a type is stronger, as on the server.
 */
export function destination(
  group: ReplayGroup,
  replacements: Replacement[],
  partNames: string[],
): { address: Address; more: number } {
  const changes = [
    ...replacements.filter((r) => r.typeName === null),
    ...replacements.filter((r) => r.typeName !== null && r.typeName === group.typeName),
  ];
  const changed: Record<string, string> = Object.assign({}, ...changes.map((r) => r.address.parts));
  const finals = group.addresses.map(({ address }) => ({ parts: { ...address.parts, ...changed } }));
  const different = new Set(finals.map((a) => JSON.stringify(Object.entries(a.parts).sort()))).size;
  // If every part is replaced, the addresses that the summary does not list are the same one too.
  const unlisted = partNames.every((name) => name in changed) ? 0 : group.addressCount - group.addresses.length;
  return { address: finals[0] ?? { parts: changed }, more: Math.max(0, different - 1) + unlisted };
}

export const percent = (sent: number, planned: number) => (planned > 0 ? Math.floor((sent * 100) / planned) : 0);
