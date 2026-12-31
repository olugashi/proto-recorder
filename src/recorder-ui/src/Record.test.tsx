import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import { connection, json, none, recording, startApp, stopped } from './test/server';
import { texts } from './texts';

beforeEach(() => {
  window.location.hash = '';
});

const item = (name: RegExp) => screen.findByRole('treeitem', { name });
const startButton = () => screen.getByRole<HTMLButtonElement>('button', { name: texts.startRecording });

describe('before a recording', () => {
  it('says why it cannot start', async () => {
    const { user } = startApp('record');
    await item(/OvenReading/);
    await waitFor(() => expect(screen.getByText(texts.issues['plan-empty'])).toBeTruthy());
    expect(startButton().disabled).toBe(true);

    await user.click(await item(/Order/));
    expect(screen.getByText(texts.needsAddressReason('Order'))).toBeTruthy();
    expect(screen.getByText(texts.needsAddress)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: texts.enterAddress }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByRole('textbox', { name: /Topic/ }), 'orders');
    await user.click(within(dialog).getByRole('button', { name: texts.save }));
    await waitFor(() => expect(startButton().disabled).toBe(false));
  });

  it('asks for a connection', async () => {
    startApp('record', { 'GET /api/connections': () => json([]) });
    expect(await screen.findByText(texts.noConnection)).toBeTruthy();
  });

  it('sends the chosen messages, filters and addresses as the plan', async () => {
    const { user, bodies, routes } = startApp('record', {
      'POST /api/recorder/start': () => {
        routes['GET /api/recorder'] = () => json(recording);
        return json(recording);
      },
    });
    await user.click(await item(/OvenReading/));
    await user.click(screen.getByRole('button', { name: texts.filter }));
    await user.type(screen.getByRole('textbox', { name: texts.filterLabel('OvenReading') }), 'temperature > 200');

    // The check of a module chooses all its messages, and a second click none.
    (await item(/^shop/)).focus();
    await user.keyboard(' ');
    expect((await item(/^shop/)).getAttribute('aria-checked')).toBe('true');
    expect((await item(/^oven/)).getAttribute('aria-checked')).toBe('mixed');
    await user.keyboard(' ');
    expect(screen.getByText(texts.chosenCount(1, 3))).toBeTruthy();

    await user.click(screen.getByRole('button', { name: texts.addAddress }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByRole('textbox', { name: /Topic/ }), 'debug');
    await user.click(within(dialog).getByRole('button', { name: texts.add }));

    await waitFor(() => expect(startButton().disabled).toBe(false));
    await user.click(startButton());
    expect(await screen.findByRole('button', { name: texts.stop })).toBeTruthy();
    expect(bodies('POST /api/recorder/start')).toEqual([
      {
        name: '',
        connectionId: connection.id,
        plan: {
          messages: [{ typeName: 'oven.v1.OvenReading', address: null, filter: 'temperature > 200' }],
          otherAddresses: [{ parts: { topic_name: 'debug' } }],
        },
      },
    ]);
  });

  it('shows where a filter is wrong, and does not start', async () => {
    const { user, bodies } = startApp('record', {
      'POST /api/filters/check': () =>
        json({ code: 'filter-invalid', parameters: { problem: 'value-expected', position: '14' } }, 422),
    });
    await user.click(await item(/OvenReading/));
    await user.click(screen.getByRole('button', { name: texts.filter }));
    await user.click(screen.getByRole('textbox', { name: texts.filterLabel('OvenReading') }));
    await user.paste('temperature > ?x');
    // The filter is checked a moment after typing, not at once.
    expect(bodies('POST /api/filters/check')).toEqual([]);

    const alert = await screen.findByRole('alert', {}, { timeout: 2000 });
    expect(alert.textContent).toContain(texts.filterProblems['value-expected']);
    expect(alert.querySelector('u')?.textContent).toBe('?x');
    expect(alert.textContent).toContain('temperature > ?x');
    expect(screen.getByText(texts.wrongFilterReason('OvenReading'))).toBeTruthy();
    expect(startButton().disabled).toBe(true);
    expect(bodies('POST /api/filters/check')).toEqual([{ typeName: 'oven.v1.OvenReading', text: 'temperature > ?x' }]);
  });

  it('keeps the choice on another screen, and drops what a new ICD does not have', async () => {
    const { user, routes } = startApp('record');
    await user.click(await item(/OvenReading/));
    await user.click(await item(/Order/));
    await user.click(screen.getByRole('tab', { name: texts.tabIcd }));
    await user.click(screen.getByRole('tab', { name: texts.tabRecord }));
    expect((await item(/Order/)).getAttribute('aria-checked')).toBe('true');

    const { sample } = await import('./test/sample');
    routes['PUT /api/icd'] = () => json({ ...sample, messages: sample.messages.slice(0, 2) });
    await user.upload(screen.getByLabelText(texts.chooseFile), new File(['\n\u0001'], 'next.binpb'));
    expect(await screen.findByText(texts.chosenCount(1, 2))).toBeTruthy();
  });

  it('loads a saved choice and saves one with a name', async () => {
    const plan = { messages: [{ typeName: 'oven.v1.OvenAlarm', address: null, filter: null }], otherAddresses: [] };
    const { user, bodies } = startApp('record', {
      'GET /api/plans': () => json([{ name: 'Alarms', plan }]),
      'PUT /api/plans': none,
    });
    await item(/OvenAlarm/);
    await user.click(screen.getByRole('button', { name: texts.choice }));
    await user.click(await screen.findByRole('button', { name: 'Alarms' }));
    expect((await item(/OvenAlarm/)).getAttribute('aria-checked')).toBe('true');

    await user.click(screen.getByRole('button', { name: texts.choice }));
    await user.click(await screen.findByRole('button', { name: texts.saveChoice }));
    await user.type(await screen.findByRole('textbox', { name: /Name/ }), 'Copy');
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: texts.save }));
    expect(bodies('PUT /api/plans')).toEqual([{ name: 'Copy', plan }]);
  });
});

describe('during and after a recording', () => {
  const running = {
    ...recording,
    connected: false,
    fileSize: 1_500_000,
    messages: 12,
    types: [
      { typeName: 'oven.v1.OvenReading', messages: 10, bytes: 2000, rejected: 0, rate: 2 },
      { typeName: null, messages: 2, bytes: 10, rejected: 0, rate: 0 },
    ],
    plan: {
      messages: ['oven.v1.OvenReading', 'oven.v1.OvenAlarm'].map((typeName) => ({ typeName, address: null, filter: null })),
      otherAddresses: [],
    },
    gapCount: 1,
    gaps: [
      { time: '2026-05-01T10:00:05Z', from: '2026-05-01T10:00:00Z', kind: 'Overload', lost: 7, reason: 'slow' },
    ],
    waitingFor: [{ parts: { topic_name: 'later' } }],
  };

  it('shows counts, gaps and a lost connection, and survives a request without an answer', async () => {
    const { routes, calls, user } = startApp('icd', { 'GET /api/recorder': () => json(running) });
    // The header shows the recording on every screen.
    await user.click(await screen.findByRole('button', { name: new RegExp(texts.recordingNow) }));
    expect(window.location.hash).toBe('#/record');

    const table = await screen.findByRole('table', { name: texts.recordedMessages });
    expect(within(table).getByRole('row', { name: /OvenReading 10 2\.0 2\.0 kB/ })).toBeTruthy();
    expect(within(table).getByRole('row', { name: new RegExp(texts.notRecognized) })).toBeTruthy();

    // The page was loaded during the recording, and still knows what was chosen.
    expect(within(table).getByRole('row', { name: /OvenAlarm 0/ })).toBeTruthy();
    expect((await item(/OvenAlarm/)).getAttribute('aria-checked')).toBe('true');
    expect(screen.getByText(texts.connectionLost)).toBeTruthy();
    expect(screen.getByText(texts.gapCount(1))).toBeTruthy();
    expect(screen.getByText(/too many messages, duration 00:00:05, at least 7 messages/)).toBeTruthy();
    expect(screen.getByText(texts.waitingFor('Topic: later'))).toBeTruthy();
    expect(screen.getByText('1.5 MB')).toBeTruthy();
    expect(screen.queryByText(texts.rejected)).toBeNull();

    routes['GET /api/recorder'] = () => {
      throw new TypeError('down');
    };
    expect(await screen.findByText(texts.unreachable, {}, { timeout: 2000 })).toBeTruthy();
    expect(screen.getByText('1.5 MB')).toBeTruthy();
    const before = calls.length;
    routes['GET /api/recorder'] = () => json({ ...running, connected: true, fileSize: 3_000_000 });
    expect(await screen.findByText('3.0 MB', {}, { timeout: 2000 })).toBeTruthy();
    expect(screen.queryByText(texts.unreachable)).toBeNull();
    expect(calls.length).toBeGreaterThan(before);
  });

  it('locks the choice, stops, and offers a new recording', async () => {
    const plan = { messages: [{ typeName: 'oven.v1.OvenReading', address: null, filter: null }], otherAddresses: [] };
    const { user, routes } = startApp('record', {
      'POST /api/recorder/start': () => {
        routes['GET /api/recorder'] = () => json({ ...recording, plan });
        return json({ ...recording, plan });
      },
      'POST /api/recorder/stop': () => json({ ...recording, plan, state: 'Stopped' }),
    });
    await user.click(await item(/OvenReading/));
    await waitFor(() => expect(startButton().disabled).toBe(false));
    await user.click(startButton());
    await screen.findByRole('button', { name: texts.stop });
    await user.click(await item(/Order/));
    expect((await item(/Order/)).getAttribute('aria-checked')).toBe('false');

    await user.click(screen.getByRole('button', { name: texts.stop }));
    expect(await screen.findByText(texts.stored)).toBeTruthy();
    expect(screen.getByRole('row', { name: /OvenReading 0 0 B/ })).toBeTruthy();
    expect(screen.queryByText(texts.perSecond)).toBeNull();
    await user.click(screen.getByRole('button', { name: texts.newRecording }));
    expect(startButton()).toBeTruthy();
  });

  it('shows why a recording ended', async () => {
    startApp('record', {
      'GET /api/recorder': () =>
        json({ ...stopped, id: 'r1', problem: { code: 'disk-almost-full', parameters: { reason: '500' } } }),
    });
    expect(await screen.findByText(/less than 500 MB are free/)).toBeTruthy();
  });
});
