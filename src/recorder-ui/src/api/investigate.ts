import { command, jsonBody, query } from './client';
import type { MessageContent, OpenRecording, Rows, SavedFilter, SearchStatus, Timeline } from './types';

const recordingUrl = (id: string) => `/api/recordings/${encodeURIComponent(id)}`;
const searchUrl = (search: string) => `/api/searches/${encodeURIComponent(search)}`;

export const getRecording = (id: string) => query<OpenRecording>(recordingUrl(id));
export const createSearch = (id: string, conditions: string[]) =>
  query<SearchStatus>(`${recordingUrl(id)}/searches`, jsonBody('POST', { conditions }));
export const getSearch = (search: string) => query<SearchStatus>(searchUrl(search));
export const deleteSearch = (search: string) => command(searchUrl(search), { method: 'DELETE' });

export const getRows = (search: string, from: number, count: number, columns: string[], signal: AbortSignal) => {
  const parameters = new URLSearchParams({ from: String(from), count: String(count) });
  for (const column of columns) parameters.append('column', column);
  return query<Rows>(`${searchUrl(search)}/rows?${parameters}`, { signal });
};

export const getTimeline = (search: string, buckets: number) =>
  query<Timeline>(`${searchUrl(search)}/timeline?buckets=${buckets}`);
export const getPosition = (search: string, time: string) =>
  query<{ index: number }>(`${searchUrl(search)}/position?${new URLSearchParams({ time })}`);

export const getMessage = (id: string, number: number, signal: AbortSignal) =>
  query<MessageContent>(`${recordingUrl(id)}/messages/${number}`, { signal });
export const checkCondition = (id: string, text: string) =>
  command(`${recordingUrl(id)}/filter/check`, jsonBody('POST', { text }));

export const getFilters = () => query<SavedFilter[]>('/api/filters');
export const saveFilter = (filter: SavedFilter) => command('/api/filters', jsonBody('PUT', filter));
export const deleteFilter = (name: string) =>
  command(`/api/filters?${new URLSearchParams({ name })}`, { method: 'DELETE' });
