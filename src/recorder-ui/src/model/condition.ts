import type { IcdMessage } from '../api/types';
import { texts } from '../texts';
import { formatClock } from './format';
import { groupByModule, partLabel } from './messages';

export type Operator = '==' | '!=' | '>' | '<' | '>=' | '<=' | '~=';
export type Value = string | number | boolean;

const name = String.raw`\$?[A-Za-z_](?:\["[^"]*"\]|[A-Za-z0-9_.[\]])*`;
const namePattern = new RegExp(`^${name}$`);
export const numberPattern = /^-?\d+(\.\d+)?$/;

/** A name followed by a key. Other keys than letters, digits and `_` are in brackets. Null if it cannot be written. */
export function joinName(base: string, key: string): string | null {
  if (/^\w+$/.test(key) && (base !== '' || /^[A-Za-z_]/.test(key))) return base ? `${base}.${key}` : key;
  return base && !key.includes('"') ? `${base}["${key}"]` : null;
}

/** A text has no escapes. Null if it contains both kinds of quotes. */
export function quote(text: string): string | null {
  if (!text.includes('"')) return `"${text}"`;
  return text.includes("'") ? null : `'${text}'`;
}

/** Numbers that the language cannot write, such as 1e-7, become texts. */
export function literal(value: Value): string | null {
  if (typeof value === 'boolean') return String(value);
  if (typeof value === 'number' && numberPattern.test(String(value))) return String(value);
  return quote(String(value));
}

/** Null if the filter language cannot express it. */
export function comparison(field: string, operator: Operator, value: Value): string | null {
  const text = literal(value);
  return text === null || !namePattern.test(field) ? null : `${field} ${operator} ${text}`;
}

/** One condition for several choices of one level. */
export function anyOf(comparisons: (string | null)[]): string | null {
  return comparisons.length === 0 || comparisons.includes(null) ? null : comparisons.join(' || ');
}

export const equalsAny = (field: string, values: string[]) => anyOf(values.map((v) => comparison(field, '==', v)));

/** A module of which all messages are chosen stands for them. */
export function messageCondition(messages: IcdMessage[], chosen: ReadonlySet<string>): string | null {
  return anyOf(
    groupByModule(messages).flatMap(([module, members]) => {
      const picked = members.filter((m) => chosen.has(m.typeName));
      return picked.length === members.length && members.length > 1
        ? [comparison('$module', '==', module)]
        : picked.map((m) => comparison('$message', '==', m.name));
    }),
  );
}

export function timeCondition(from: string | null, to: string | null): string | null {
  const parts = [from && comparison('$time', '>=', from), to && comparison('$time', '<=', to)].filter(Boolean);
  return parts.length === 0 ? null : parts.join(' && ');
}

export const notRecognized = '$recognized == false';
export const damaged = '$damaged == true';

const bound = String.raw`\$time\s*[<>]=\s*(?:"[^"]*"|'[^']*')`;
const timePattern = new RegExp(String.raw`^\s*${bound}(?:\s*&&\s*${bound})?\s*$`);

export const isTimeCondition = (condition: string) => timePattern.test(condition);

export interface TimeBounds {
  from: string | null;
  to: string | null;
}

export function timeBounds(condition: string): TimeBounds {
  const bounds: TimeBounds = { from: null, to: null };
  for (const [, direction, , time] of condition.matchAll(/\$time\s*([<>])=\s*(["'])(.*?)\2/g)) {
    // A time without a zone is UTC.
    const utc = /T[\d:.]+$/.test(time) ? `${time}Z` : time;
    bounds[direction === '>' ? 'from' : 'to'] = utc;
  }
  return bounds;
}

export interface Comparison {
  name: string;
  operator: Operator;
  value: string;
}

/** Comparisons that are joined by one operator only, each also as it is written. Null for any other text. */
function scan(condition: string, joint: '&&' | '||'): (Comparison & { text: string })[] | null {
  const pattern = new RegExp(
    String.raw`\s*((${name})\s*(==|!=|>=|<=|~=|>|<)\s*("[^"]*"|'[^']*'|-?\d+(?:\.\d+)?|[A-Za-z_]\w*))\s*(${joint === '&&' ? '&&' : '\\|\\|'}|$)`,
    'y',
  );
  const result: (Comparison & { text: string })[] = [];
  for (;;) {
    const match = pattern.exec(condition);
    if (!match) return null;
    const [, text, field, operator, value, next] = match;
    result.push({ text, name: field, operator: operator as Operator, value: /^["']/.test(value) ? value.slice(1, -1) : value });
    if (!next) return result;
  }
}

/** Comparisons that are joined by `||` only. Null for any other text. */
export const simpleComparisons = (condition: string): Comparison[] | null => scan(condition, '||');

/** The conditions of a filter that must all be true. A text that is not that simple is one condition. */
export function splitConditions(filter: string): string[] {
  if (!filter.trim()) return [];
  return [...new Set(scan(filter, '&&')?.map((c) => c.text) ?? [filter.trim()])];
}

export const joinConditions = (conditions: string[]): string =>
  conditions.length < 2 ? conditions.join('') : conditions.map((c) => (scan(c, '&&') ? c : `(${c})`)).join(' && ');

const isMessage = (field: string) => field === '$message' || field === '$module';

/** The place where a condition was made. It is `text` if no other place can show it. */
export type Origin =
  | { kind: 'message'; chosen: string[] }
  | { kind: 'time'; bounds: TimeBounds }
  | { kind: '$sender' | '$receiver'; values: string[] }
  | { kind: 'value'; comparison: Comparison }
  | { kind: 'more' }
  | { kind: 'text' };

export function originOf(condition: string, messages: IcdMessage[]): Origin {
  if (isTimeCondition(condition)) return { kind: 'time', bounds: timeBounds(condition) };
  if (condition === notRecognized || condition === damaged) return { kind: 'more' };
  const parts = simpleComparisons(condition);
  if (!parts) return { kind: 'text' };
  const [first] = parts;
  const choices = parts.every((p) => p.operator === '==');
  if (choices && parts.every((p) => isMessage(p.name))) {
    const chosen = messages.filter((m) =>
      parts.some((p) => p.value === (p.name === '$module' ? m.module : m.name)),
    );
    return { kind: 'message', chosen: chosen.map((m) => m.typeName) };
  }
  if (choices && (first.name === '$sender' || first.name === '$receiver') && parts.every((p) => p.name === first.name))
    return { kind: first.name, values: parts.map((p) => p.value) };
  if (parts.length > 1 || /^\$(module|message|recognized|damaged|time)$/.test(first.name)) return { kind: 'text' };
  return { kind: 'value', comparison: first };
}

/** `$property.headers["x-tenant"]` is shown as "headers.x-tenant". */
const shortPath = (path: string) => path.replace(/\["([^"]*)"\]/g, '.$1').replace(/^\./, '');

function levelName(field: string): string {
  const level = /^\$(address|property)(?=[.[])/.exec(field);
  if (!level) return texts.levels[field] ?? field;
  const rest = shortPath(field.slice(level[0].length));
  return level[1] === 'address' ? partLabel(rest) : texts.propertyName(rest);
}

function describeTime(condition: string): string {
  const { from, to } = timeBounds(condition);
  const clock = (time: string) => (Number.isNaN(Date.parse(time)) ? time : formatClock(time));
  if (from && to) return texts.timeRange(clock(from), clock(to));
  return from ? texts.timeFrom(clock(from)) : texts.timeTo(clock(to ?? ''));
}

/** A condition that has only one level in words, any other one as it is. */
export function describeCondition(condition: string): string {
  if (isTimeCondition(condition)) return describeTime(condition);
  if (condition === notRecognized) return texts.notInIcd;
  if (condition === damaged) return texts.markDamaged;
  const parts = simpleComparisons(condition);
  if (!parts) return condition;
  const [first] = parts;
  const choices = parts.every((p) => p.operator === '==');

  if (choices && parts.every((p) => isMessage(p.name)))
    return `${texts.levels.$message}: ${parts
      .map((p) => (p.name === '$module' ? texts.moduleValue(p.value) : p.value))
      .join(', ')}`;
  if (choices && parts.every((p) => p.name === first.name))
    return `${levelName(first.name)}: ${parts.map((p) => p.value).join(', ')}`;
  if (parts.length > 1) return condition;
  const operator = first.operator === '~=' ? texts.contains : first.operator;
  return `${levelName(first.name)} ${operator} ${first.value}`;
}

/**
 * Adds a condition, or puts it in the place of another one. A selection of time replaces an earlier one. With null, the
 * condition at `replaces` is removed.
 */
export function withCondition(conditions: string[], added: string | null, replaces: number | null = null): string[] {
  const time = added !== null && isTimeCondition(added) ? conditions.findIndex(isTimeCondition) : -1;
  const at = replaces ?? (time < 0 ? null : time);
  if (at === null) return added === null || conditions.includes(added) ? conditions : [...conditions, added];
  return conditions.flatMap((c, i) => {
    if (i === at) return added === null ? [] : [added];
    return c === added ? [] : [c];
  });
}
