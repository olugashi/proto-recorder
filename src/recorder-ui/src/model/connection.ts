import type { Connection, ConnectionInput, Transport } from '../api/types';

const defaults = (transport: Transport | undefined) =>
  Object.fromEntries(
    (transport?.settings ?? []).filter((s) => s.type !== 'Secret').map((s) => [s.name, s.default]),
  );

export function newConnection(transport: Transport | undefined): ConnectionInput {
  return { name: '', kind: transport?.kind ?? '', allowSending: false, markSent: true, settings: defaults(transport), secrets: {} };
}

export function editConnection(connection: Connection, transports: Transport[]): ConnectionInput {
  const transport = transports.find((t) => t.kind === connection.kind);
  const { name, kind, allowSending, markSent, settings } = connection;
  return { name, kind, allowSending, markSent, settings: { ...defaults(transport), ...settings }, secrets: {} };
}

/** An empty password field means that the stored password stays. */
export function toInput(form: ConnectionInput): ConnectionInput {
  return { ...form, secrets: Object.fromEntries(Object.entries(form.secrets).filter(([, value]) => value !== '')) };
}
