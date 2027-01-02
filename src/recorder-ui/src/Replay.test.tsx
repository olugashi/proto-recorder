import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import type {
  MessageContent,
  OpenRecording,
  ReplayStatus,
  ReplaySummary,
  SearchStatus,
  SentEntry,
} from './api/types';
import { sample } from './test/sample';
import { connection, json, noReplay, none, recording, startApp, stopped, type Answer } from './test/server';
import { texts } from './texts';

beforeEach(() => {
  window.location.hash = '';
});

const opened: OpenRecording = {
  recording: {
    id: 'r1',
    name: 'Morning',
    description: '',
    connection: 'Test bench',
    transportKind: 'sample',
    icdName: 'Bakery',
    icdVersion: '1.0.0',
    started: '2026-05-01T10:00:00Z',
    ended: '2026-05-01T10:01:40Z',
    messages: 3,
    gaps: 0,
    fileSize: 100,
    completed: true,
    problem: null,
    damaged: false,
  },
  icd: sample,
  types: ['oven.v1.OvenReading'],
  gaps: [],
};

const message: MessageContent = {
  number: 1,
  time: '2026-05-01T10:00:00Z',
  typeName: 'oven.v1.OvenReading',
  address: { parts: { topic_name: 'bakery.readings' } },
  hint: null,
  size: 4,
  properties: {},
  content: {},
  unknown: [],
  error: null,
  body: '',
};

const search: SearchStatus = { id: 's1', total: 3, scanned: 3, matches: 3, done: true, problem: null };

const group = {
  typeName: 'oven.v1.OvenReading',
  messages: 2,
  first: '2026-05-01T10:00:00Z',
  last: '2026-05-01T10:01:00Z',
  addresses: [{ address: { parts: { topic_name: 'bakery.readings' } }, messages: 2 }],
  addressCount: 1,
};

const summary: ReplaySummary = {
  id: 'sum1',
  recordingId: 'r1',
  recordingName: 'Morning',
  transportKind: 'sample',
  types: [group, { ...group, typeName: null, messages: 1, last: '2026-05-01T10:01:40Z' }],
};

const sender = { ...connection, allowSending: true };

const running: ReplayStatus = {
  ...noReplay,
  state: 'Running',
  id: 'p1',
  recordingId: 'r1',
  recordingName: 'Morning',
  connection: 'Test bench',
  planned: 4,
  sent: 1,
};

async function openRecording(answers: Record<string, Answer> = {}) {
  const app = startApp('recordings/r1', {
    'GET /api/connections': () => json([sender]),
    'GET /api/recordings/r1': () => json(opened),
    'POST /api/recordings/r1/searches': () => json(search),
    'DELETE /api/searches/s1': none,
    'GET /api/searches/s1/rows': () => json({ from: 0, rows: [{ ...message, index: 0, damaged: false, unknownFields: false, values: [] }] }),
    'GET /api/searches/s1/timeline': () => json({ from: opened.recording.started, to: opened.recording.ended, all: [], matches: [] }),
    'GET /api/recordings/r1/messages/1': () => json(message),
    'GET /api/filters': () => json([]),
    'POST /api/replay/summary': () => json(summary),
    'POST /api/replay/start': () => json(running),
    ...answers,
  });
  await waitFor(() =>
    expect(screen.getByRole<HTMLButtonElement>('button', { name: texts.replayButton }).disabled).toBe(false),
  );
  return app;
}

async function openDialog(answers: Record<string, Answer> = {}) {
  const app = await openRecording(answers);
  await app.user.click(screen.getByRole('button', { name: texts.replayButton }));
  const dialog = within(await screen.findByRole('dialog', { name: texts.replayTitle }));
  await dialog.findByRole('table', { name: texts.replayTable });
  return { ...app, dialog };
}

const sendButton = (count: number) => ({ name: texts.sendMessages(texts.replayMessages(count), sender.name) });

describe('the replay dialog', () => {
  it('shows the summary, and sends what the user confirmed', async () => {
    const { user, dialog, bodies } = await openDialog();
    expect(dialog.getByRole('status').textContent).toBe('2 messages, 00:01:00');
    expect(dialog.getByRole('row', { name: /OvenReading 2 Topic: bakery.readings/ })).toBeTruthy();
    expect(dialog.getByText(texts.sendTo(sender.name))).toBeTruthy();

    await user.click(dialog.getByRole('checkbox', { name: texts.includeUnrecognized(1) }));
    expect(dialog.getByRole('status').textContent).toBe('3 messages, 00:01:40');

    await user.click(dialog.getByRole('combobox', { name: texts.speed }));
    await user.click(await screen.findByRole('option', { name: texts.speeds.scaled }));
    expect(dialog.getByRole('status').textContent).toBe('3 messages, 00:00:50');
    await user.clear(dialog.getByRole('spinbutton', { name: texts.times }));
    expect(dialog.getByText(texts.reasonSpeed)).toBeTruthy();
    expect(dialog.getByRole<HTMLButtonElement>('button', sendButton(3)).disabled).toBe(true);
    await user.type(dialog.getByRole('spinbutton', { name: texts.times }), '4');

    await user.click(dialog.getByRole('button', { name: texts.otherAddresses }));
    await user.type(dialog.getByRole('textbox', { name: 'Topic' }), 'test.all');
    await user.click(dialog.getByRole('button', { name: texts.addAnother }));
    await user.click(dialog.getAllByRole('combobox', { name: texts.addressFor })[1]);
    await user.click(await screen.findByRole('option', { name: 'OvenReading' }));
    await user.type(dialog.getAllByRole('textbox', { name: 'Topic' })[1], 'test.oven');
    expect(dialog.getByRole('row', { name: /OvenReading 2 Topic: test.oven/ })).toBeTruthy();
    expect(dialog.getByRole('row', { name: new RegExp(`${texts.notInIcd} 1 Topic: test.all`) })).toBeTruthy();

    await user.click(dialog.getByRole('button', sendButton(3)));
    await waitFor(() => expect(window.location.hash).toBe('#/replay'));
    expect(screen.queryByRole('dialog')).toBeNull();
    expect(bodies('POST /api/replay/summary')).toEqual([{ recordingId: 'r1', conditions: [], number: null }]);
    expect(bodies('POST /api/replay/start')).toStrictEqual([
      {
        summaryId: 'sum1',
        connectionId: 'c1',
        connectionName: 'Test bench',
        connectionSettings: sender.settings,
        messages: 3,
        includeUnrecognized: true,
        timing: { mode: 'Original', factor: 4, rate: 1 },
        replacements: [
          { typeName: null, address: { parts: { topic_name: 'test.all' } } },
          { typeName: 'oven.v1.OvenReading', address: { parts: { topic_name: 'test.oven' } } },
        ],
      },
    ]);
  });

  it('cannot send without a connection that allows it, and reads the list again', async () => {
    const { user, dialog, routes } = await openDialog({ 'GET /api/connections': () => json([connection]) });
    expect(dialog.getByText(texts.noSendingConnection)).toBeTruthy();
    expect(dialog.getByRole<HTMLButtonElement>('button', { name: texts.sendNothing('2 messages') }).disabled).toBe(true);

    await user.click(dialog.getByRole('button', { name: texts.connections }));
    const connections = await screen.findByRole('dialog', { name: texts.connectionsTitle });
    routes['GET /api/connections'] = () => json([sender]);
    await user.click(within(connections).getByRole('button', { name: texts.close }));
    await waitFor(() => expect(dialog.getByRole<HTMLButtonElement>('button', sendButton(2)).disabled).toBe(false));
  });

  it('sends a single message, also one that is not in the ICD', async () => {
    const { user, bodies } = await openRecording({
      'POST /api/replay/summary': () =>
        json({ ...summary, types: [{ ...group, typeName: null, messages: 1 }] }),
    });
    await user.click(await screen.findByRole('tab', { name: texts.properties }));
    await user.click(screen.getByRole('button', { name: texts.replayMessage }));
    const dialog = within(await screen.findByRole('dialog', { name: texts.replayTitle }));
    expect((await dialog.findByRole('status')).textContent).toBe('1 message');
    expect(dialog.queryByRole('checkbox')).toBeNull();
    expect(dialog.queryByRole('combobox', { name: texts.speed })).toBeNull();
    await user.click(dialog.getByRole('button', sendButton(1)));
    expect(bodies('POST /api/replay/summary')).toEqual([{ recordingId: 'r1', conditions: [], number: 1 }]);
    expect(bodies('POST /api/replay/start')[0]).toMatchObject({ messages: 1, includeUnrecognized: true });
  });

  it('shows why the server refuses, and counts again if needed', async () => {
    const { user, dialog, bodies } = await openDialog({
      'POST /api/replay/start': () => json({ code: 'replay-summary-missing', parameters: {} }, 422),
    });
    await user.click(dialog.getByRole('button', sendButton(2)));
    expect((await dialog.findByRole('alert')).textContent).toBe(texts.issues['replay-summary-missing']);
    await waitFor(() => expect(bodies('POST /api/replay/summary')).toHaveLength(2));
    await waitFor(() => expect(dialog.getByRole<HTMLButtonElement>('button', sendButton(2)).disabled).toBe(false));
  });
});

describe('the replay screen', () => {
  /** Each command changes the status that the server reports. */
  function start(status: ReplayStatus, screenName = 'replay', answers: Record<string, Answer> = {}) {
    let current = status;
    const command = (next: Partial<ReplayStatus>) => () => json((current = { ...current, ...next }));
    return startApp(screenName, {
      'GET /api/replay': () => json(current),
      'POST /api/replay/pause': command({ state: 'Paused' }),
      'POST /api/replay/continue': command({ state: 'Running' }),
      'POST /api/replay/next': command({ sent: 2 }),
      'POST /api/replay/stop': command({ state: 'Ended' }),
      ...answers,
    });
  }

  it('pauses, sends the next message, continues and stops', async () => {
    const { user, calls } = start({ ...running, next: 'oven.v1.OvenAlarm', nextIn: '00:00:05', behind: '00:00:01.5' });
    expect(await screen.findByText(texts.sentOf('1', '4'))).toBeTruthy();
    expect(screen.getByText(texts.nextMessage('OvenAlarm', '00:00:05'))).toBeTruthy();
    expect(screen.getByText(texts.behind('1.5'))).toBeTruthy();
    expect(screen.queryByRole('button', { name: texts.sendNext })).toBeNull();

    await user.click(screen.getByRole('button', { name: texts.pause }));
    await user.click(await screen.findByRole('button', { name: texts.sendNext }));
    expect(await screen.findByText(texts.sentOf('2', '4'))).toBeTruthy();
    await user.click(screen.getByRole('button', { name: texts.resume }));
    await user.click(await screen.findByRole('button', { name: texts.stop }));
    expect(await screen.findByText(texts.stoppedAfter('2', '4'))).toBeTruthy();
    expect(screen.queryByRole('button', { name: texts.stop })).toBeNull();
    expect(calls.filter((c) => c.key.startsWith('POST')).map((c) => c.url.split('/').pop())).toEqual([
      'pause',
      'next',
      'continue',
      'stop',
    ]);
    await user.click(screen.getByRole('button', { name: texts.openRecording }));
    expect(window.location.hash).toBe('#/recordings/r1');
  });

  it('shows in the header of every screen that it sends', async () => {
    const { user, routes } = start(running, 'icd');
    const indicator = await screen.findByRole('button', { name: new RegExp(texts.sendingTo('Test bench')) });
    expect(indicator.textContent).toContain('25%');
    routes['GET /api/replay'] = () => json({ ...running, state: 'Paused' });
    await waitFor(() => expect(indicator.textContent).toContain(texts.paused), { timeout: 2000 });
    await user.click(indicator);
    expect(window.location.hash).toBe('#/replay');
  });

  it('shows a lost connection and the failures', async () => {
    const { routes } = start({
      ...running,
      state: 'Paused',
      counts: { accepted: 1, noReceiver: 2, refused: 0, notConfirmed: 3 },
      problem: { code: 'replay-connection-lost', parameters: {} },
      failures: [
        {
          typeName: 'oven.v1.OvenReading',
          address: { parts: { topic_name: 'x' } },
          status: 'NoReceiver',
          reason: 'no queue',
          messages: 2,
        },
      ],
    });
    expect(await screen.findByText(texts.connectionBroke(3, false))).toBeTruthy();
    const failures = screen.getByRole('table', { name: texts.failures });
    expect(within(failures).getByRole('row', { name: /OvenReading Topic: x Nobody receives no queue 2/ })).toBeTruthy();
    expect(screen.getByText(texts.arrived)).toBeTruthy();
    expect(screen.queryByText(texts.results.Refused)).toBeNull();

    routes['GET /api/replay'] = () => {
      throw new TypeError('down');
    };
    expect(await screen.findByText(texts.unreachable, {}, { timeout: 2000 })).toBeTruthy();
  });

  it('shows what was sent before', async () => {
    const entry: SentEntry = {
      id: 'old',
      started: '2026-05-01T10:00:00Z',
      ended: '2026-05-01T10:01:00Z',
      source: 'Evening',
      connection: 'Lab',
      planned: 10,
      counts: { accepted: 8, noReceiver: 2, refused: 0, notConfirmed: 0 },
    };
    start({ ...running, state: 'Ended', sent: 4, late: 2, counts: { ...running.counts, accepted: 4 } }, 'replay', {
      'GET /api/sent': () => json([entry, { ...entry, id: 'crashed', source: 'Night', ended: null }]),
    });
    const history = await screen.findByRole('table', { name: texts.sentBefore });
    expect(within(history).getByRole('row', { name: /Evening Lab 8 of 10 arrived, nobody receives 2/ })).toBeTruthy();
    expect(within(history).getByRole('row', { name: new RegExp(`Night Lab ${texts.programStopped('8', '10')}`) })).toBeTruthy();
    expect(screen.getByText(`${texts.allSent(4)} ${texts.late(2)}`)).toBeTruthy();
  });

  it('does not say that all is well if messages did not arrive', async () => {
    start({ ...running, state: 'Ended', sent: 4, counts: { accepted: 3, noReceiver: 0, refused: 1, notConfirmed: 0 } }, 'replay');
    expect(await screen.findByText(texts.someArrived(3, 4))).toBeTruthy();
    expect(screen.queryByText(texts.allSent(4))).toBeNull();
  });

  it('leads to the recordings if nothing was sent', async () => {
    const { user } = start(noReplay);
    expect(await screen.findByText(texts.nothingSent)).toBeTruthy();
    await user.click(screen.getByRole('button', { name: texts.recordings }));
    expect(window.location.hash).toBe('#/recordings');
  });
});

describe('record and connections', () => {
  it('offers to mark sent messages if sending is allowed', async () => {
    const { user, bodies } = startApp('icd', { 'PUT /api/connections/c1': () => json(sender) });
    await user.click(screen.getByRole('button', { name: texts.connections }));
    await screen.findByRole('button', { name: connection.name });
    expect(screen.queryByRole('checkbox', { name: texts.markSent })).toBeNull();
    await user.click(screen.getByRole('checkbox', { name: texts.allowSending }));
    const mark = screen.getByRole<HTMLInputElement>('checkbox', { name: texts.markSent });
    expect(mark.checked).toBe(true);
    await user.click(mark);
    await user.click(screen.getByRole('button', { name: texts.save }));
    await waitFor(() => expect(bodies('PUT /api/connections/c1')[0]).toMatchObject({ markSent: false }));
  });

  it('records sent messages only if asked', async () => {
    const { user, bodies } = startApp('record', {
      'GET /api/connections': () => json([sender]),
      'POST /api/recorder/start': () => json(recording),
    });
    await user.click(await screen.findByRole('treeitem', { name: /OvenReading/ }));
    await user.click(await screen.findByRole('checkbox', { name: texts.includeReplayed }));
    const start = screen.getByRole<HTMLButtonElement>('button', { name: texts.startRecording });
    await waitFor(() => expect(start.disabled).toBe(false));
    await user.click(start);
    expect(bodies('POST /api/recorder/start')[0].plan.includeReplayed).toBe(true);
  });

  it('says how many sent messages were left out', async () => {
    startApp('record', { 'GET /api/recorder': () => json({ ...stopped, id: 'r1', replayed: 3 }) });
    expect(await screen.findByText(texts.leftOut(3))).toBeTruthy();
  });
});
