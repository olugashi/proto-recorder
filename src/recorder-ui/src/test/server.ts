import { render } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createElement } from 'react';
import { vi } from 'vitest';
import type { Connection, RecorderStatus, Transport } from '../api/types';
import { App } from '../App';
import { ColorModeProvider } from '../colorMode';
import { sample } from './sample';

export const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status });
export const none = () => new Response(null, { status: 204 });

export const transport: Transport = {
  kind: 'sample',
  name: 'Sample',
  settings: [
    { name: 'host', label: 'Host', type: 'Text', required: true, default: 'localhost' },
    { name: 'password', label: 'Password', type: 'Secret', required: false, default: '' },
  ],
  addressParts: [{ name: 'topic_name', label: 'Topic', required: true, hint: '' }],
};

export const connection: Connection = {
  id: 'c1',
  name: 'Test bench',
  kind: 'sample',
  allowSending: false,
  settings: { host: 'localhost' },
  storedSecrets: ['password'],
};

export const stopped: RecorderStatus = {
  state: 'Stopped',
  id: null,
  name: '',
  plan: null,
  started: '',
  duration: '00:00:00',
  connected: false,
  fileSize: 0,
  messages: 0,
  rejected: 0,
  types: [],
  gapCount: 0,
  gaps: [],
  waitingFor: [],
  problem: null,
};

export const recording: RecorderStatus = {
  ...stopped,
  state: 'Recording',
  id: 'r1',
  name: 'Morning',
  duration: '00:01:02.1230000',
  connected: true,
};

export type Answer = () => Response;

/** Renders the program with a server that answers by method and path. The keys look like `GET /api/recorder`. */
export function startApp(screen: string, answers: Record<string, Answer> = {}) {
  window.location.hash = `#/${screen}`;
  const routes: Record<string, Answer> = {
    'GET /api/icd': () => json(sample),
    'GET /api/transports': () => json([transport]),
    'GET /api/connections': () => json([connection]),
    'GET /api/recorder': () => json(stopped),
    'GET /api/recordings': () => json([]),
    'POST /api/filters/check': none,
    ...answers,
  };
  const calls: { key: string; url: string; body: BodyInit | null | undefined }[] = [];
  vi.stubGlobal('fetch', async (url: string, init?: RequestInit) => {
    const key = `${init?.method ?? 'GET'} ${url.split('?')[0]}`;
    calls.push({ key, url, body: init?.body });
    const answer = routes[key];
    if (!answer) throw new TypeError(`No answer for ${key}`);
    return answer();
  });
  render(createElement(ColorModeProvider, null, createElement(App)));
  const bodies = (key: string) => calls.filter((c) => c.key === key).map((c) => JSON.parse(String(c.body)));
  return { calls, bodies, routes, user: userEvent.setup() };
}
