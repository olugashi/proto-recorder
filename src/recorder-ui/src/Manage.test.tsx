import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';
import type { Recording } from './api/types';
import { connection, json, none, startApp } from './test/server';
import { texts } from './texts';

beforeEach(() => {
  window.location.hash = '';
});

const openDialog = async (answers: Parameters<typeof startApp>[1]) => {
  const app = startApp('icd', answers);
  await app.user.click(screen.getByRole('button', { name: texts.connections }));
  await screen.findByRole('button', { name: connection.name });
  return app;
};

describe('connections', () => {
  it('never shows a stored password, and sends one only if it was typed', async () => {
    const { user, bodies } = await openDialog({ 'PUT /api/connections/c1': () => json(connection) });
    const password = () => screen.getByLabelText<HTMLInputElement>(/^Password/);
    expect(password().value).toBe('');
    expect(screen.getByText(texts.storedSecret)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: texts.save }));
    await waitFor(() => expect(bodies('PUT /api/connections/c1')).toHaveLength(1));
    await user.type(password(), 'x');
    await user.clear(password());
    await user.click(screen.getByRole('button', { name: texts.save }));
    await waitFor(() => expect(bodies('PUT /api/connections/c1')).toHaveLength(2));
    await user.type(password(), 'secret');
    await user.click(screen.getByRole('button', { name: texts.save }));
    await waitFor(() => expect(bodies('PUT /api/connections/c1')).toHaveLength(3));
    await user.click(screen.getByRole('button', { name: texts.removeSecret }));
    await user.click(screen.getByRole('button', { name: texts.save }));
    await waitFor(() => expect(bodies('PUT /api/connections/c1')).toHaveLength(4));

    expect(bodies('PUT /api/connections/c1').map((b) => b.secrets)).toEqual([
      {},
      {},
      { password: 'secret' },
      { password: null },
    ]);
  });

  it('shows the result of a test, and asks before it deletes', async () => {
    const { user, calls } = await openDialog({
      'POST /api/connections/test': () =>
        json({ code: 'connection-failed', parameters: { reason: 'refused' } }, 422),
      'DELETE /api/connections/c1': none,
    });
    await user.click(screen.getByRole('button', { name: texts.testConnection }));
    expect(await screen.findByText('The connection does not work: refused')).toBeTruthy();
    expect(calls[calls.length - 1].url).toBe('/api/connections/test?id=c1');

    await user.click(screen.getByRole('button', { name: texts.delete }));
    expect(await screen.findByText(texts.deleteConnectionQuestion(connection.name))).toBeTruthy();
    expect(calls.some((c) => c.key.startsWith('DELETE'))).toBe(false);
    await user.click(screen.getByRole('button', { name: texts.confirmDelete }));
    await waitFor(() => expect(calls.some((c) => c.key === 'DELETE /api/connections/c1')).toBe(true));
  });
});

const stored: Recording = {
  id: 'r1',
  name: 'Morning',
  description: 'Oven 2',
  connection: 'Test bench',
  transportKind: 'sample',
  icdName: 'Bakery',
  icdVersion: '1.0.0',
  started: '2026-05-01T10:00:00Z',
  ended: '2026-05-01T10:01:05Z',
  messages: 1234,
  gaps: 2,
  fileSize: 2_000_000,
  completed: false,
  problem: null,
  damaged: false,
};

describe('recordings', () => {
  it('lists, marks, and asks before it deletes', async () => {
    const { user, calls } = startApp('recordings', {
      'GET /api/recordings': () => json([stored, { ...stored, id: 'r2', damaged: true }]),
      'DELETE /api/recordings/r1': none,
    });
    const row = await screen.findByRole('row', { name: /Morning/ });
    expect(row.textContent).toContain('00:01:05');
    expect(row.textContent).toContain('1,234');
    expect(row.textContent).toContain(texts.markNotCompleted);
    expect(row.textContent).toContain(texts.markGaps(2));
    expect(within(row).getByRole('link', { name: texts.export }).getAttribute('href')).toBe('/api/recordings/r1/file');
    const damaged = screen.getByRole('row', { name: new RegExp(texts.markDamaged) });
    expect(within(damaged).getByRole<HTMLButtonElement>('button', { name: texts.edit }).disabled).toBe(true);

    await user.click(within(row).getByRole('button', { name: texts.delete }));
    expect(await screen.findByText(texts.deleteRecordingQuestion('Morning'))).toBeTruthy();
    expect(calls.some((c) => c.key.startsWith('DELETE'))).toBe(false);
    await user.click(screen.getByRole('button', { name: texts.confirmDelete }));
    await waitFor(() => expect(calls.some((c) => c.key === 'DELETE /api/recordings/r1')).toBe(true));
  });

  it('shows why a file cannot be imported', async () => {
    const { user, calls } = startApp('recordings', {
      'POST /api/recordings': () => json({ code: 'import-not-a-recording', parameters: {} }, 422),
    });
    expect(await screen.findByText(texts.noRecordings)).toBeTruthy();
    const file = new File(['x'], 'other.txt');
    await user.upload(screen.getByLabelText(texts.chooseRecording), file);
    expect(await screen.findByText(texts.issues['import-not-a-recording'])).toBeTruthy();
    expect(calls.find((c) => c.key === 'POST /api/recordings')?.body).toBe(file);
  });
});
