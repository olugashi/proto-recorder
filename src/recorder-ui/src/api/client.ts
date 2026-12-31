import type { Icd, Issue } from './types';

export class ServerUnreachable extends Error {}

export class UnexpectedStatus extends Error {
  constructor(readonly status: number) {
    super(`Status ${status}`);
  }
}

/** The server refused, and says why. */
export class IssueError extends Error {
  constructor(readonly issue: Issue) {
    super(issue.code);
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

async function check(response: Response): Promise<Response> {
  if (response.ok) return response;
  if ([404, 409, 422].includes(response.status)) {
    const issue = (await response.json().catch(() => null)) as Issue | null;
    if (issue?.code) throw new IssueError(issue);
  }
  throw new UnexpectedStatus(response.status);
}

export async function query<T>(url: string, init?: RequestInit): Promise<T> {
  return (await (await check(await send(url, init))).json()) as T;
}

/** A request whose answer has no content that is needed. */
export async function command(url: string, init?: RequestInit): Promise<void> {
  await check(await send(url, init));
}

export function jsonBody(method: string, body: unknown): RequestInit {
  return { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) };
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
