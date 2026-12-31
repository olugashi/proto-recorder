import { describe, expect, it } from 'vitest';
import { field, sample } from '../test/sample';
import { emptyChoice, fromPlan, groupState, startBlocker, toggleMessages, type Choice } from './choice';
import { formatDuration, formatRate, formatSize } from './format';
import { fieldRows, rangeText, showsOptional, typeText } from './fields';
import { issueText } from './issues';
import { groupByModule, partLabel, searchMessages } from './messages';

describe('texts of a field', () => {
  it('names types in plain words', () => {
    expect(typeText(sample, field(1, 'a', { kind: 'UInt32' }))).toBe('number');
    expect(typeText(sample, field(1, 'a', { kind: 'Bool', repeated: true }))).toBe('list of yes/no');
    expect(typeText(sample, field(1, 'a', { kind: 'Message', typeName: 'oven.v1.Node' }))).toBe('Node');
  });

  it('names the key and value of a map', () => {
    const entry = {
      fullName: 'x.Entry',
      description: '',
      fields: [field(1, 'key'), field(2, 'value', { kind: 'Int32' })],
    };
    const icd = { ...sample, types: { ...sample.types, 'x.Entry': entry } };
    const map = field(1, 'a', { kind: 'Message', typeName: 'x.Entry', repeated: true, map: true });
    expect(typeText(icd, map)).toBe('map of text to number');
  });

  it('shows unit and range', () => {
    expect(rangeText(field(1, 'a', { unit: '°C', min: 0, max: 350 }))).toBe('°C, 0 … 350');
    expect(rangeText(field(1, 'a', { min: 1 }))).toBe('at least 1');
    expect(rangeText(field(1, 'a'))).toBe('');
  });

  it('shows optional only for a simple type outside a group', () => {
    expect(showsOptional(field(1, 'a', { optional: true }))).toBe(true);
    expect(showsOptional(field(1, 'a', { optional: true, oneOf: 'b' }))).toBe(false);
    expect(showsOptional(field(1, 'a', { optional: true, kind: 'Message' }))).toBe(false);
  });
});

describe('messages', () => {
  it('searches names, modules, sender, receiver and address parts in any case', () => {
    expect(searchMessages(sample.messages, 'KITCH').map((m) => m.name)).toEqual(['Order']);
    expect(searchMessages(sample.messages, 'readings').map((m) => m.name)).toEqual(['OvenReading']);
    expect(searchMessages(sample.messages, 'oven')).toHaveLength(2);
  });

  it('groups by module and labels address parts', () => {
    expect(groupByModule(sample.messages).map(([m, all]) => [m, all.length])).toEqual([
      ['oven', 2],
      ['shop', 1],
    ]);
    expect(partLabel('topic_name')).toBe('Topic name');
  });
});

it('visits only opened structures', () => {
  const open = new Set(['/2', '/2/2']);
  const rows = fieldRows(sample, 'oven.v1.OvenReading', open);
  expect(rows.map((r) => r.id)).toEqual(['/1', '/2', '/2/1', '/2/2', '/2/2/1', '/2/2/2', '/3']);
});

it('puts the parameters into the text of an issue', () => {
  expect(issueText({ code: 'icd-package-invalid', parameters: { reason: 'broken' } })).toBe(
    'The package cannot be loaded: broken',
  );
});

describe('formats', () => {
  it('writes duration, size and rate', () => {
    expect(formatDuration('00:01:02.1230000')).toBe('00:01:02');
    expect(formatDuration('1.02:03:04')).toBe('1 d 02:03:04');
    expect([0, 999, 1500, 25_000_000].map(formatSize)).toEqual(['0 B', '999 B', '1.5 kB', '25 MB']);
    expect([0, 0.4, 12.6, 5000].map(formatRate)).toEqual(['0', '0.4', '13', '5,000']);
  });
});

describe('choice', () => {
  it('is half checked when only some messages of a module are chosen', () => {
    const oven = sample.messages.slice(0, 2);
    const some = toggleMessages(emptyChoice, oven.slice(0, 1));
    expect(groupState(oven, some.chosen)).toBe('mixed');
    const all = toggleMessages(some, oven);
    expect(groupState(oven, all.chosen)).toBe(true);
    expect(groupState(oven, toggleMessages(all, oven).chosen)).toBe(false);
  });

  it('gives the first reason that stops the start', () => {
    const parts = [{ name: 'topic_name', label: 'Topic', required: true, hint: '' }];
    const reason = (choice: Choice, connection = true, wrong: string[] = []) =>
      startBlocker(sample, connection, choice, parts, new Set(wrong));
    const reading = toggleMessages(emptyChoice, [sample.messages[0]]);

    expect(startBlocker(null, false, emptyChoice, parts, new Set())).toBe('Load an ICD first.');
    expect(reason(emptyChoice, false)).toBe('Create a connection first.');
    expect(reason(emptyChoice)).toBe('Choose at least one message.');
    expect(reason(toggleMessages(emptyChoice, sample.messages))).toBe('OvenAlarm needs an address.');
    const filtered = { ...reading, filters: { 'oven.v1.OvenReading': 'x >' } };
    expect(reason(filtered, true, ['oven.v1.OvenReading'])).toBe('The filter of OvenReading is not valid.');
    expect(reason(reading)).toBeNull();
  });

  it('drops what the ICD does not have', () => {
    const plan = { messages: [{ typeName: 'gone', address: null, filter: 'a' }], otherAddresses: [] };
    const choice = fromPlan(plan, sample);
    expect(choice.chosen.size).toBe(0);
    expect(choice.filters).toEqual({});
  });
});
