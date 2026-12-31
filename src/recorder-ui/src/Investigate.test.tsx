import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { MessageContent, OpenRecording, Recording, Row, SearchStatus, Timeline } from './api/types';
import { json, none, startApp, type Answer } from './test/server';
import { sample } from './test/sample';
import { texts } from './texts';

beforeEach(() => {
  window.location.hash = '';
});

const recording: Recording = {
  id: 'r1',
  name: 'Morning',
  description: '',
  connection: 'Test bench',
  transportKind: 'sample',
  icdName: 'Bakery',
  icdVersion: '1.0.0',
  started: '2026-05-01T10:00:00.000Z',
  ended: '2026-05-01T10:01:40.000Z',
  messages: 3,
  gaps: 1,
  fileSize: 100,
  completed: true,
  problem: null,
  damaged: false,
};

const opened: OpenRecording = {
  recording,
  icd: sample,
  types: ['oven.v1.OvenReading', 'oven.v1.OvenAlarm'],
  gaps: [
    {
      afterMessage: 1,
      from: '2026-05-01T10:00:10Z',
      time: '2026-05-01T10:00:15Z',
      kind: 'Disconnected',
      lost: 0,
      reason: '',
    },
  ],
};

const row = (index: number, more: Partial<Row> = {}): Row => ({
  index,
  number: index + 1,
  time: '2026-05-01T10:00:01.500Z',
  typeName: 'oven.v1.OvenReading',
  address: { parts: {} },
  hint: null,
  size: 12,
  damaged: false,
  unknownFields: false,
  values: [],
  ...more,
});

const rows = [
  row(0),
  row(1, { typeName: 'oven.v1.OvenAlarm', damaged: true }),
  row(2, { typeName: null, hint: 'old.Type' }),
];

const message = (number: number, more: Partial<MessageContent> = {}): MessageContent => ({
  number,
  time: '2026-05-01T10:00:01.500Z',
  typeName: 'oven.v1.OvenReading',
  address: { parts: { topic_name: 'bakery.readings' } },
  hint: null,
  size: 4,
  properties: { headers: { 'x-tenant': 'north' } },
  content: { temperature: 210, state: 'IDLE' },
  unknown: [],
  error: null,
  body: btoa('abcd'),
  ...more,
});

const done = (id: string, matches = 3): SearchStatus => ({ id, total: 3, scanned: 3, matches, done: true, problem: null });

const timeline: Timeline = { from: recording.started, to: recording.ended, all: [1, 2], matches: [1, 2] };

/** Each search gets the next number. */
function start(answers: Record<string, Answer> = {}) {
  let searches = 0;
  const routes: Record<string, Answer> = {
    'GET /api/recordings/r1': () => json(opened),
    'POST /api/recordings/r1/searches': () => json(done(`s${++searches}`)),
    'GET /api/recordings/r1/messages/1': () => json(message(1)),
    'GET /api/recordings/r1/messages/2': () => json(message(2)),
    'GET /api/recordings/r1/messages/3': () =>
      json(message(3, { typeName: null, content: null, hint: 'old.Type', properties: {} })),
    'GET /api/filters': () => json([]),
    ...answers,
  };
  for (const id of ['s1', 's2', 's3', 's4']) {
    routes[`DELETE /api/searches/${id}`] ??= none;
    routes[`GET /api/searches/${id}/rows`] ??= () => json({ from: 0, rows });
    routes[`GET /api/searches/${id}/timeline`] ??= () => json(timeline);
  }
  const app = startApp('recordings/r1', routes);
  const conditions = () => app.bodies('POST /api/recordings/r1/searches').map((b) => b.conditions);
  return { ...app, conditions };
}

const button = (name: string | RegExp) => screen.getByRole('button', { name });
const grid = () => screen.findByRole('grid', { name: texts.messageTable });
const details = () => screen.getByRole('region', { name: texts.messageDetails });

describe('opening', () => {
  it('opens a recording from the list, and selects its first message', async () => {
    const app = startApp('recordings', {
      'GET /api/recordings': () => json([recording]),
      'GET /api/recordings/r1': () => json({ ...opened, recording: { ...recording, messages: 0 } }),
      'POST /api/recordings/r1/searches': () => json(done('s1', 0)),
      'DELETE /api/searches/s1': none,
      'GET /api/searches/s1/timeline': () => json(timeline),
    });
    await app.user.click(await screen.findByRole('button', { name: texts.open }));
    expect(window.location.hash).toBe('#/recordings/r1');
    expect(await screen.findByText(texts.emptyRecording)).toBeTruthy();
  });

  it('shows why a recording cannot be opened', async () => {
    startApp('recordings/r1', {
      'GET /api/recordings/r1': () => json({ code: 'recording-missing', parameters: {} }, 404),
    });
    expect((await screen.findByRole('alert')).textContent).toBe(texts.issues['recording-missing']);
  });

  it('shows the table with gaps and marks, and the content of the first message', async () => {
    start();
    const table = await grid();
    expect(await within(table).findByText('old.Type')).toBeTruthy();
    expect(table.getAttribute('aria-rowcount')).toBe('4');
    expect(within(table).getByText(texts.markDamaged)).toBeTruthy();
    expect(within(table).getByText('Gap: connection lost, 00:00:05')).toBeTruthy();
    expect(screen.getByText(texts.matches('3', '3'))).toBeTruthy();
    expect(await within(details()).findByRole('treeitem', { name: /temperature/ })).toBeTruthy();
  });
});

describe('filters', () => {
  it('adds messages in place, and removes the chip', async () => {
    const { user, conditions } = start();
    await grid();
    await user.click(button(texts.filterMessage));
    const picker = await screen.findByRole('dialog');
    expect(within(picker).queryByRole('treeitem', { name: /Order/ })).toBeNull();
    await user.click(within(picker).getByRole('button', { name: texts.showAllMessages }));
    expect(within(picker).getByRole('treeitem', { name: /Order/ })).toBeTruthy();
    within(picker).getByRole('treeitem', { name: /OvenAlarm/ }).focus();
    await user.keyboard(' ');
    within(picker).getByRole('treeitem', { name: /Order/ }).focus();
    await user.keyboard(' ');
    await user.keyboard('{Escape}');

    await user.click(await screen.findByRole('button', { name: 'Message: OvenAlarm, Order' }));
    const again = await screen.findByRole('dialog');
    expect(within(again).getByRole('treeitem', { name: /OvenAlarm/ }).getAttribute('aria-checked')).toBe('true');
    await user.keyboard('{Escape}');
    await user.click(button(texts.removeFilter('Message: OvenAlarm, Order')));
    expect(conditions()).toEqual([
      [],
      ['$message == "OvenAlarm"'],
      ['$message == "OvenAlarm" || $message == "Order"'],
      [],
    ]);
  });

  it('adds a value with its operator, and a state', async () => {
    const { user, conditions } = start();
    await grid();
    await user.click(button(texts.filterValue));
    const form = await screen.findByRole('dialog');
    await user.type(within(form).getByRole('combobox', { name: texts.field }), 'temp');
    await user.click(screen.getByRole('option', { name: 'temperature' }));
    await user.click(within(form).getByRole('combobox', { name: texts.operator }));
    await user.click(screen.getByRole('option', { name: texts.operators['>'] }));
    await user.type(within(form).getByRole('textbox', { name: texts.value }), '200');
    await user.click(within(form).getByRole('button', { name: texts.add }));
    expect(await screen.findByRole('button', { name: 'temperature > 200' })).toBeTruthy();

    await user.click(button(texts.filterMore));
    await user.click(await screen.findByRole('button', { name: texts.notInIcd }));
    await waitFor(() => expect(conditions()[2]).toEqual(['temperature > 200', '$recognized == false']));
  });

  it('checks a filter that is written as text, suggests, and shows where it is wrong', async () => {
    let wrong = true;
    const { user, conditions } = start({
      'POST /api/recordings/r1/filter/check': () =>
        wrong ? json({ code: 'filter-invalid', parameters: { problem: 'value-expected', position: '9' } }, 422) : none(),
    });
    await grid();
    await user.click(button(texts.filterMore));
    await user.click(await screen.findByRole('button', { name: texts.writeFilter }));
    const input = await screen.findByRole('combobox', { name: texts.textFilterLabel });
    await user.type(input, 'sta');
    await user.keyboard('{Enter}');
    expect((input as HTMLInputElement).value).toBe('state');
    await user.type(input, ' == ');
    expect(await screen.findByRole('option', { name: '"IDLE"' })).toBeTruthy();
    await user.type(input, '?{Enter}');
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain(texts.filterProblems['value-expected']);
    expect(alert.querySelector('u')?.textContent).toBe('?');

    wrong = false;
    await user.type(input, '{Backspace}');
    await user.keyboard('{Enter}');
    expect((input as HTMLInputElement).value).toBe('state == "IDLE"');
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('button', { name: 'state: IDLE' })).toBeTruthy();
    expect(conditions()[1]).toEqual(['state == "IDLE"']);
  });

  it('filters by a value, a header and a column from the details', async () => {
    const { user, conditions, calls } = start();
    await grid();
    await user.click(await within(details()).findByRole('button', { name: texts.valueActions('temperature') }));
    await user.click(screen.getByRole('menuitem', { name: texts.showOnly }));
    expect(await screen.findByRole('button', { name: 'temperature: 210' })).toBeTruthy();

    // With the keyboard.
    const state = await within(details()).findByRole('treeitem', { name: /state/ });
    state.focus();
    await user.keyboard('{Enter}');
    await user.click(screen.getByRole('menuitem', { name: texts.addColumn }));
    expect(await screen.findByRole('columnheader', { name: /state/ })).toBeTruthy();
    await waitFor(() => expect(calls.some((c) => c.url.includes('/s2/rows?from=0&count=100&column=state'))).toBe(true));

    await user.click(within(details()).getByRole('tab', { name: texts.properties }));
    await user.click(within(details()).getByRole('button', { name: texts.valueActions('x-tenant') }));
    await user.click(screen.getByRole('menuitem', { name: texts.hideValue }));
    await waitFor(() => expect(conditions()[2]).toEqual(['temperature == 210', '$property.headers["x-tenant"] != "north"']));
  });

  it('marks the condition that the server refuses', async () => {
    let searches = 0;
    const { user } = start({
      'GET /api/filters': () => json([{ name: 'Old', conditions: ['weight > 1'] }]),
      'POST /api/recordings/r1/searches': () =>
        searches++ === 0
          ? json(done('s1'))
          : json({ code: 'filter-field-unknown', parameters: { field: 'weight', condition: '0', position: '0' } }, 422),
    });
    await grid();
    await user.click(button(texts.filterMore));
    await user.click(await screen.findByRole('button', { name: 'Old' }));
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('The message has no field weight.');
    expect(alert.querySelector('u')?.textContent).toBe('weight');
  });

  it('counts while the search runs, and says if nothing matches', async () => {
    let polls = 0;
    const running = { id: 's1', total: 1000, scanned: 10, matches: 3, done: false, problem: null };
    start({
      'POST /api/recordings/r1/searches': () => json(running),
      'GET /api/searches/s1': () => json(++polls < 2 ? { ...running, scanned: 500 } : { ...done('s1', 0), total: 1000 }),
    });
    expect(await screen.findByText(`${texts.matches('3', '1,000')} ${texts.soFar}`)).toBeTruthy();
    expect(screen.getByRole('progressbar', { name: texts.searching })).toBeTruthy();
    expect(await screen.findByText(texts.noFilterMatch, {}, { timeout: 2000 })).toBeTruthy();
  });

  it('starts the search again if the server does not know it any more', async () => {
    const { conditions } = start({
      'GET /api/searches/s1/rows': () => json({ code: 'search-missing', parameters: {} }, 404),
    });
    expect(await screen.findByText('old.Type')).toBeTruthy();
    expect(conditions()).toEqual([[], []]);
    expect(screen.queryByRole('alert')).toBeNull();
  });
});

describe('table and details', () => {
  it('moves the selection with the keys, and shows a message that is not recognized', async () => {
    const { user } = start();
    const table = await grid();
    await within(table).findByText('old.Type');
    table.focus();
    await user.keyboard('{End}');
    expect(await within(details()).findByText(texts.notRecognizedMessage)).toBeTruthy();
    expect(within(details()).getByRole('tab', { name: texts.bytesTab }).getAttribute('aria-selected')).toBe('true');
    expect(details().querySelector('pre')?.textContent).toContain('61 62 63 64');
    const selected = () => table.querySelector('[aria-selected="true"]')?.getAttribute('aria-rowindex');
    expect(selected()).toBe('4');
    expect(table.getAttribute('aria-activedescendant')).toBe(table.querySelector('[aria-selected="true"]')?.id);
    await user.keyboard('{ArrowUp}');
    expect(selected()).toBe('3');
    await user.click(within(details()).getByRole('button', { name: texts.previous }));
    expect(selected()).toBe('2');
  });

  it('asks only for the visible rows of a large recording', async () => {
    const { user, calls } = start({
      'POST /api/recordings/r1/searches': () => json({ ...done('s1', 3_000_000), total: 3_000_000 }),
    });
    const table = await grid();
    table.focus();
    await user.keyboard('{End}');
    await waitFor(() => expect(calls.some((c) => c.url.includes('rows?from=2999900&count=100'))).toBe(true));
    expect(within(table).getAllByRole('row').length).toBeLessThan(30);
  });

  it('selects a time on the time line, and replaces it', async () => {
    const { conditions, calls } = start({ 'GET /api/searches/s1/position': () => json({ index: 2 }) });
    await grid();
    const line = await screen.findByRole('img', { name: /Time line/ });
    line.getBoundingClientRect = () => ({ left: 0, width: 100 }) as DOMRect;
    // The test environment has no real pointer to capture.
    (line as Element).setPointerCapture = () => undefined;
    const drag = (from: number, to: number) => {
      fireEvent.pointerDown(line, { button: 0, clientX: from });
      fireEvent.pointerMove(line, { clientX: to });
      fireEvent.pointerUp(line, { clientX: to });
    };

    drag(50, 50);
    await waitFor(() => expect(calls.some((c) => c.url.includes('/position?time=2026-05-01T10%3A00%3A50.000Z'))).toBe(true));

    drag(10, 20);
    await screen.findByRole('button', { name: /^Time: .+ – .+/ });
    drag(40, 30);
    await waitFor(() => expect(conditions()).toHaveLength(3));
    expect(conditions()[2]).toEqual(['$time >= "2026-05-01T10:00:30.000Z" && $time <= "2026-05-01T10:00:40.000Z"']);
  });
});

vi.setConfig({ testTimeout: 15000 });
