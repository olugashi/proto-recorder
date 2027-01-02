import { jsonBody, query } from './client';
import type { ReplayRequest, ReplaySource, ReplayStatus, ReplaySummary, SentEntry } from './types';

export const prepareReplay = (source: ReplaySource, signal: AbortSignal) =>
  query<ReplaySummary>('/api/replay/summary', { ...jsonBody('POST', source), signal });
export const startReplay = (request: ReplayRequest) =>
  query<ReplayStatus>('/api/replay/start', jsonBody('POST', request));
export const getReplay = () => query<ReplayStatus>('/api/replay');
export const controlReplay = (action: 'pause' | 'continue' | 'next' | 'stop') =>
  query<ReplayStatus>(`/api/replay/${action}`, { method: 'POST' });
export const getSent = () => query<SentEntry[]>('/api/sent');
