import type { Address, Icd, IcdMessage } from '../api/types';
import type { TreeRow } from './fields';

/** Messages that contain the search text, without regard to upper and lower case. */
export function searchMessages(messages: IcdMessage[], search: string): IcdMessage[] {
  const part = search.trim().toLowerCase();
  if (!part) return messages;
  return messages.filter((m) =>
    [m.name, m.module, ...Object.values(m.address?.parts ?? {})].some((value) =>
      value.toLowerCase().includes(part),
    ),
  );
}

/** The ICD with the addresses of a connection. */
export const withAddresses = (icd: Icd, addresses: Record<string, Address> | null | undefined): Icd =>
  addresses
    ? { ...icd, messages: icd.messages.map((m) => ({ ...m, address: addresses[m.typeName] ?? m.address })) }
    : icd;

/** By module, in the order of the ICD. */
export function groupByModule(messages: IcdMessage[]): [string, IcdMessage[]][] {
  const groups = new Map<string, IcdMessage[]>();
  for (const message of messages) {
    const group = groups.get(message.module);
    if (group) group.push(message);
    else groups.set(message.module, [message]);
  }
  return [...groups];
}

export type MessageRow = TreeRow &
  ({ module: string; count: number; message?: undefined } | { message: IcdMessage; module?: undefined });

export const groupId = (module: string) => `group:${module}`;

/** The visible rows of the message list: each module, and below it its messages unless it is collapsed. */
export function messageRows(messages: IcdMessage[], collapsed: ReadonlySet<string>): MessageRow[] {
  const groups = groupByModule(messages);
  return groups.flatMap(([module, members], g): MessageRow[] => {
    const id = groupId(module);
    const expanded = !collapsed.has(id);
    const group: MessageRow = {
      id,
      level: 1,
      parentId: null,
      posInSet: g + 1,
      setSize: groups.length,
      expanded,
      module,
      count: members.length,
    };
    if (!expanded) return [group];
    return [
      group,
      ...members.map((message, i): MessageRow => ({
        id: message.typeName,
        level: 2,
        parentId: id,
        posInSet: i + 1,
        setSize: members.length,
        message,
      })),
    ];
  });
}

/** `topic_name` becomes "Topic name". */
export function partLabel(name: string): string {
  const spaced = name.replace(/_/g, ' ');
  return spaced.charAt(0).toUpperCase() + spaced.slice(1);
}
