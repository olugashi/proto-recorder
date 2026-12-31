import type { Gap, GapMark } from '../api/types';
import { texts } from '../texts';
import { formatSeconds, secondsBetween } from './format';

/** Empty for a gap of less than a second. */
export function gapDurationText({ from, time }: Gap): string {
  const seconds = secondsBetween(from, time);
  return seconds >= 1 ? formatSeconds(seconds) : '';
}

export const gapLine = (gap: Gap) =>
  texts.gapLine([texts.gapReasons[gap.kind], gapDurationText(gap)].filter(Boolean).join(', '));

/**
 * The gaps between two rows that follow each other in the table. Without a previous number the row is the first one, and
 * without a next number the previous one is the last.
 */
export function gapsBetween(gaps: GapMark[], previous: number | null, next: number | null): GapMark[] {
  return gaps.filter(
    ({ afterMessage }) => (previous === null || afterMessage >= previous) && (next === null || afterMessage < next),
  );
}
