import type { Icd, Issue } from './types';

export class ServerUnreachable extends Error {}

export class UnexpectedStatus extends Error {
  constructor(readonly status: number) {
    super(`Status ${status}`);
  }
}

export interface Identity {
  name: string;
  version: string;
}

export type LoadResult = { icd: Icd } | { issue: Issue };

async function send(url: string, init?: RequestInit): Promise<Response> {
  try {
    return await fetch(url, init);
  } catch {
    throw new ServerUnreachable();
  }
}

/** Null if no ICD is loaded. */
export async function getIcd(): Promise<Icd | null> {
  const response = await send('/api/icd');
  if (response.status === 204) return null;
  if (!response.ok) throw new UnexpectedStatus(response.status);
  return (await response.json()) as Icd;
}

export async function putIcd(file: File, identity?: Identity): Promise<LoadResult> {
  const query = identity ? `?${new URLSearchParams({ ...identity })}` : '';
  const response = await send(`/api/icd${query}`, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/octet-stream' },
    body: file,
  });
  if (response.ok) return { icd: (await response.json()) as Icd };
  if (response.status === 422 || response.status === 409) return { issue: (await response.json()) as Issue };
  throw new UnexpectedStatus(response.status);
}
