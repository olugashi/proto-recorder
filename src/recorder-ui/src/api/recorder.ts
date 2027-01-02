import { command, jsonBody, query } from './client';
import type { Connection, ConnectionInput, Plan, RecorderStatus, Recording, SavedPlan, Transport } from './types';

export const getTransports = () => query<Transport[]>('/api/transports');
export const getConnections = () => query<Connection[]>('/api/connections');

export const saveConnection = (id: string | null, input: ConnectionInput) =>
  query<Connection>(
    id === null ? '/api/connections' : `/api/connections/${encodeURIComponent(id)}`,
    jsonBody(id === null ? 'POST' : 'PUT', input),
  );

export const deleteConnection = (id: string) =>
  command(`/api/connections/${encodeURIComponent(id)}`, { method: 'DELETE' });

export const testConnection = (id: string | null, input: ConnectionInput) =>
  command(`/api/connections/test${id === null ? '' : `?${new URLSearchParams({ id })}`}`, jsonBody('POST', input));

/** The file is a configuration file of the system. */
export const loadAddresses = (id: string, file: File) =>
  query<Connection>(`/api/connections/${encodeURIComponent(id)}/addresses`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/octet-stream' },
    body: file,
  });

export const getPlans = () => query<SavedPlan[]>('/api/plans');
export const savePlan = (plan: SavedPlan) => command('/api/plans', jsonBody('PUT', plan));
export const deletePlan = (name: string) =>
  command(`/api/plans?${new URLSearchParams({ name })}`, { method: 'DELETE' });

export const checkFilter = (typeName: string, text: string) =>
  command('/api/filters/check', jsonBody('POST', { typeName, text }));

export const getRecorder = () => query<RecorderStatus>('/api/recorder');
export const startRecording = (name: string, connectionId: string, plan: Plan) =>
  query<RecorderStatus>('/api/recorder/start', jsonBody('POST', { name, connectionId, plan }));
export const stopRecording = () => query<RecorderStatus>('/api/recorder/stop', { method: 'POST' });

const recordingUrl = (id: string) => `/api/recordings/${encodeURIComponent(id)}`;

export const getRecordings = () => query<Recording[]>('/api/recordings');
export const updateRecording = (id: string, name: string, description: string) =>
  command(recordingUrl(id), jsonBody('PATCH', { name, description }));
export const deleteRecording = (id: string) => command(recordingUrl(id), { method: 'DELETE' });
export const recordingFileUrl = (id: string) => `${recordingUrl(id)}/file`;
export const importRecording = (file: File) =>
  query<Recording>('/api/recordings', {
    method: 'POST',
    headers: { 'Content-Type': 'application/octet-stream' },
    body: file,
  });
