import { describe, expect, it } from 'vitest';
import { field, sample } from '../test/sample';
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
