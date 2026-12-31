import { describe, expect, it } from 'vitest';
import { sample } from '../test/sample';
import { texts } from '../texts';
import {
  comparison,
  describeCondition,
  joinConditions,
  joinName,
  messageCondition,
  originOf,
  quote,
  splitConditions,
  timeCondition,
  withCondition,
} from './condition';
import { valueRows } from './content';
import { formatClock } from './format';
import { gapsBetween } from './gap';
import { hexLines } from './hex';
import { fieldPaths } from './paths';
import { blockLength, blocksFor, maxScrollHeight, rowAtScroll, scrollAtRow, scrollHeight } from './rows';
import { suggest, vocabulary } from './suggest';

describe('conditions', () => {
  it('splits a filter into conditions, and joins them without a change of the meaning', () => {
    const filter = 'a > 1 && b == "x && y" && c.d[0] == true';
    expect(splitConditions(filter)).toEqual(['a > 1', 'b == "x && y"', 'c.d[0] == true']);
    expect(joinConditions(splitConditions(filter))).toBe(filter);
    expect(splitConditions(' ')).toEqual([]);
    expect(joinConditions([])).toBe('');
    // What is not that simple stays one condition.
    expect(splitConditions('a > 1 || b > 2')).toEqual(['a > 1 || b > 2']);
    expect(joinConditions(['a > 1 || b > 2'])).toBe('a > 1 || b > 2');
    expect(joinConditions(['a > 1 || b > 2', 'c == 3'])).toBe('(a > 1 || b > 2) && c == 3');
    expect(splitConditions('a > ')).toEqual(['a >']);
  });

  it('quotes a text with the quote that it does not contain', () => {
    expect(quote('a')).toBe('"a"');
    expect(quote('say "a"')).toBe(`'say "a"'`);
    expect(quote(`it's "a"`)).toBeNull();
    expect(comparison('name', '==', `'"`)).toBeNull();
    expect(comparison('size', '>', 100)).toBe('size > 100');
    expect(comparison('ratio', '==', 1e-7)).toBe('ratio == "1e-7"');
  });

  it('writes other keys in brackets', () => {
    expect(joinName('$property.headers', 'x-tenant')).toBe('$property.headers["x-tenant"]');
    expect(joinName('labels', 'a b')).toBe('labels["a b"]');
    expect(joinName('labels', 'a"b')).toBeNull();
    expect(joinName('', 'temperature')).toBe('temperature');
  });

  it('describes a condition of one level in words', () => {
    expect(describeCondition('$message == "OvenReading" || $message == "OvenAlarm"')).toBe(
      'Message: OvenReading, OvenAlarm',
    );
    expect(describeCondition('$module == "oven"')).toBe('Message: all of oven');
    expect(describeCondition('$size > 100')).toBe('Size > 100');
    expect(describeCondition('$property.headers["x-tenant"] != "a"')).toBe('Property headers.x-tenant != a');
    expect(describeCondition('$address.topic_name ~= "read"')).toBe('Topic name contains read');
    expect(describeCondition('$recognized == false')).toBe(texts.notInIcd);
    expect(describeCondition('a == 1 && b == 2')).toBe('a == 1 && b == 2');
    expect(describeCondition('!(a == 1)')).toBe('!(a == 1)');
  });

  it('describes a time, which is UTC without a zone', () => {
    const condition = timeCondition('2026-05-01T10:00:00.000Z', null)!;
    expect(describeCondition(condition)).toBe(`Time: from ${formatClock('2026-05-01T10:00:00.000Z')}`);
    expect(originOf('$time <= "2026-05-01T10:00:00"', [])).toEqual({
      kind: 'time',
      bounds: { from: null, to: '2026-05-01T10:00:00Z' },
    });
  });

  it('knows where a condition was made', () => {
    expect(originOf('$module == "oven"', sample.messages)).toEqual({
      kind: 'message',
      chosen: ['oven.v1.OvenReading', 'oven.v1.OvenAlarm'],
    });
    expect(originOf('temperature > 2', [])).toMatchObject({ kind: 'value' });
    expect(originOf('a == 1 || b == 2', [])).toEqual({ kind: 'text' });
  });

  it('chooses a whole module at once', () => {
    const all = new Set(sample.messages.map((m) => m.typeName));
    expect(messageCondition(sample.messages, all)).toBe('$module == "oven" || $message == "Order"');
    expect(messageCondition(sample.messages, new Set())).toBeNull();
  });

  it('replaces an earlier time, and the edited condition', () => {
    const conditions = ['a == 1', '$time >= "x"'];
    expect(withCondition(conditions, '$time <= "y"')).toEqual(['a == 1', '$time <= "y"']);
    expect(withCondition(conditions, 'b == 1', 0)).toEqual(['b == 1', '$time >= "x"']);
    expect(withCondition(conditions, '$time >= "x"', 0)).toEqual(['$time >= "x"']);
    expect(withCondition(conditions, null, 1)).toEqual(['a == 1']);
    expect(withCondition(conditions, 'a == 1')).toBe(conditions);
  });
});

describe('suggestions', () => {
  const words = vocabulary(sample, fieldPaths(sample, ['oven.v1.OvenReading']));
  const items = (text: string, caret = text.length) => suggest(text, caret, words).items;

  it('suggests names where a name is expected', () => {
    expect(items('temp')).toEqual(['temperature']);
    expect(items('$mes')).toEqual(['$message']);
    expect(items('state == "IDLE" && temp')).toEqual(['temperature']);
    expect(items('temperature')).toEqual([]);
    expect(items('')).toEqual([]);
    expect(items('temperature > 2')).toEqual([]);
  });

  it('suggests the values after an operator, and replaces the whole value', () => {
    expect(items('state == ')).toEqual(['"IDLE"']);
    expect(items('$sender == "Ov')).toEqual(['"Oven"']);
    expect(items('state == "IDLE"')).toEqual([]);
    expect(suggest('state == "ID" && x', 12, words)).toEqual({ from: 9, to: 13, items: ['"IDLE"'] });
  });
});

describe('rows', () => {
  it('knows the blocks of the visible rows', () => {
    expect(blocksFor(99, 120)).toEqual([0, 1]);
    expect(blocksFor(0, 0)).toEqual([]);
    expect(blockLength(1, 150)).toBe(50);
  });

  it('maps a scrollbar of limited height to all rows', () => {
    expect(scrollHeight(3_000_000, 30)).toBe(maxScrollHeight);
    expect(rowAtScroll(500, 500, 2_999_980)).toBe(2_999_980);
    expect(rowAtScroll(250, 500, 1000)).toBe(500);
    expect(scrollAtRow(1_499_990, 500, 2_999_980)).toBe(250);
  });

  it('finds the gaps between two rows', () => {
    const gaps = [0, 3, 9].map((afterMessage) => ({
      afterMessage,
      from: '',
      time: '',
      kind: 'Overload' as const,
      lost: 0,
      reason: '',
    }));
    const found = (previous: number | null, next: number | null) =>
      gapsBetween(gaps, previous, next).map((g) => g.afterMessage);
    expect(found(null, 1)).toEqual([0]);
    expect(found(2, 7)).toEqual([3]);
    expect(found(9, null)).toEqual([9]);
  });
});

describe('content', () => {
  it('shows bytes in lines of 8 with their text', () => {
    const lines = hexLines(Uint8Array.from({ length: 9 }, (_, i) => 65 + i));
    expect(lines).toHaveLength(2);
    expect(lines[1]).toEqual({ offset: '00000008', hex: ['49'], text: ['I'] });
  });

  it('names each value as a filter does', () => {
    const rows = valueRows(null, null, { headers: { 'x-tenant': 'a' }, list: [1] }, '$property', new Set());
    expect(rows.map((r) => r.path)).toEqual([
      '$property.headers',
      '$property.headers["x-tenant"]',
      '$property.list',
      '$property.list[0]',
    ]);
  });
});
