import { clamp } from './rows';

/** The time at a part of the range, where 0 is its start and 1 its end. */
export function timeAt(from: string, to: string, part: number): string {
  const start = Date.parse(from);
  return new Date(Math.round(start + (Date.parse(to) - start) * clamp(part, 0, 1))).toISOString();
}

export function partOfRange(from: string, to: string, time: string): number {
  const length = Date.parse(to) - Date.parse(from);
  return length > 0 ? clamp((Date.parse(time) - Date.parse(from)) / length, 0, 1) : 0;
}

const pad = (value: number, width = 2) => String(value).padStart(width, '0');

/** The value of an input for date and time, which is local. */
export function toLocalInput(time: string): string {
  const at = new Date(time);
  if (Number.isNaN(at.getTime())) return '';
  const date = `${at.getFullYear()}-${pad(at.getMonth() + 1)}-${pad(at.getDate())}`;
  return `${date}T${pad(at.getHours())}:${pad(at.getMinutes())}:${pad(at.getSeconds())}.${pad(at.getMilliseconds(), 3)}`;
}

/** UTC in ISO form. Null if the input is empty. */
export const fromLocalInput = (value: string): string | null => (value ? new Date(value).toISOString() : null);
