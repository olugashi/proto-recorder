import { describe, expect, it } from 'vitest';
import type { ReplayGroup } from '../api/types';
import { destination, percent, plannedSeconds, timingOf, toReplacements } from './replay';

const group: ReplayGroup = {
  typeName: 'a.A',
  messages: 5,
  first: '2026-05-01T10:00:00Z',
  last: '2026-05-01T10:00:10Z',
  addresses: [
    { address: { parts: { x: '1', y: 'a' } }, messages: 3 },
    { address: { parts: { x: '2', y: 'a' } }, messages: 2 },
  ],
  addressCount: 4,
};
const later = { ...group, typeName: null, first: '2026-05-01T10:00:05Z', last: '2026-05-01T10:00:20Z' };

describe('replay', () => {
  it('builds the timing', () => {
    expect(timingOf('recorded', '', '')).toEqual({ mode: 'Original', factor: 1, rate: 1 });
    expect(timingOf('scaled', '2', '')).toEqual({ mode: 'Original', factor: 2, rate: 1 });
    expect(timingOf('rate', '', '10')).toEqual({ mode: 'Rate', factor: 1, rate: 10 });
    expect(timingOf('fastest', '', '')?.mode).toBe('Fastest');
    expect(timingOf('scaled', '', '')).toBeNull();
    expect(timingOf('rate', '', '-1')).toBeNull();
  });

  it('calculates the planned duration', () => {
    const of = (speed: Parameters<typeof timingOf>[0]) => plannedSeconds([group, later], timingOf(speed, '2', '3')!);
    expect(of('recorded')).toBe(20);
    expect(of('scaled')).toBe(10);
    expect(of('rate')).toBe(3);
    expect(of('fastest')).toBeNull();
    expect(plannedSeconds([{ ...group, messages: 1 }], timingOf('recorded', '', '')!)).toBeNull();
  });

  it('leaves out empty parts and lines', () => {
    expect(
      toReplacements([
        { typeName: null, parts: { x: '', y: 'b' } },
        { typeName: 'a.A', parts: { x: '' } },
      ]),
    ).toEqual([{ typeName: null, address: { parts: { y: 'b' } } }]);
  });

  it('shows the final address, and prefers the replacement of a type', () => {
    const replacements = [
      { typeName: 'a.A', address: { parts: { x: '9' } } },
      { typeName: null, address: { parts: { x: '8' } } },
    ];
    expect(destination(group, [], ['x', 'y'])).toEqual({ address: { parts: { x: '1', y: 'a' } }, more: 3 });
    expect(destination(group, replacements, ['x', 'y'])).toEqual({ address: { parts: { x: '9', y: 'a' } }, more: 2 });
    expect(destination(group, replacements, ['x']).more).toBe(0);
  });

  it('rounds the progress down', () => {
    expect([percent(0, 0), percent(2, 3), percent(3, 3)]).toEqual([0, 66, 100]);
  });
});
