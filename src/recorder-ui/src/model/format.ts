import type { Address, AddressPart } from '../api/types';

const units = ['B', 'kB', 'MB', 'GB', 'TB'];

/** In units of 1000, with one decimal below 10. */
export function formatSize(bytes: number): string {
  let value = bytes;
  let unit = 0;
  while (value >= 999.5 && unit < units.length - 1) {
    value /= 1000;
    unit++;
  }
  return `${unit > 0 && value < 9.95 ? value.toFixed(1) : Math.round(value)} ${units[unit]}`;
}

export function formatRate(perSecond: number): string {
  return perSecond > 0 && perSecond < 9.95 ? perSecond.toFixed(1) : formatCount(Math.round(perSecond));
}

export function formatCount(count: number): string {
  return count.toLocaleString('en-US');
}

const pad = (value: number) => String(value).padStart(2, '0');

export function formatSeconds(seconds: number): string {
  const whole = Math.max(0, Math.floor(seconds));
  const days = Math.floor(whole / 86400);
  const clock = [Math.floor(whole / 3600) % 24, Math.floor(whole / 60) % 60, whole % 60].map(pad).join(':');
  return days > 0 ? `${days} d ${clock}` : clock;
}

/** The seconds of a duration as the server writes it: `hh:mm:ss.fffffff`, with `d.` in front if there are days. */
export function durationSeconds(duration: string): number {
  const parts = /^(?:(\d+)\.)?(\d+):(\d+):(\d+(?:\.\d+)?)/.exec(duration);
  if (!parts) return NaN;
  const [, days = '0', hours, minutes, seconds] = parts;
  return Number(days) * 86400 + Number(hours) * 3600 + Number(minutes) * 60 + Number(seconds);
}

export function formatDuration(duration: string): string {
  const seconds = durationSeconds(duration);
  return Number.isNaN(seconds) ? duration : formatSeconds(seconds);
}

export function secondsBetween(from: string, to: string): number {
  return (Date.parse(to) - Date.parse(from)) / 1000;
}

export const formatTime = (time: string) => new Date(time).toLocaleTimeString();
/** Local time with milliseconds, such as "07:56:57.500". */
export function formatClock(time: string): string {
  const at = new Date(time);
  return `${pad(at.getHours())}:${pad(at.getMinutes())}:${pad(at.getSeconds())}.${String(at.getMilliseconds()).padStart(3, '0')}`;
}

export const formatDateTime = (time: string) => new Date(time).toLocaleString();

export function formatAddress({ parts }: Address, described: AddressPart[]): string {
  return Object.entries(parts)
    .filter(([, value]) => value !== '')
    .map(([name, value]) => `${described.find((p) => p.name === name)?.label ?? name}: ${value}`)
    .join(', ');
}
