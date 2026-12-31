import type { Icd } from '../api/types';
import { joinName, literal } from './condition';
import { addressParts, receivers, senders, type FieldInfo } from './paths';

export interface Vocabulary {
  names: string[];
  /** The values that can follow an operator, as they are written in a filter. */
  values: Record<string, string[]>;
}

export interface Suggestions {
  /** The part of the text that a choice replaces. */
  from: number;
  to: number;
  items: string[];
}

const maxItems = 8;
const tokenCharacter = /[\w.$[\]]/;
const none: Suggestions = { from: 0, to: 0, items: [] };

export function vocabulary(icd: Icd, fields: FieldInfo[]): Vocabulary {
  const literals = (values: string[]) => [...new Set(values)].map(literal).filter((v) => v !== null);
  const yesNo = ['true', 'false'];
  return {
    names: [
      ...fields.map((f) => f.path),
      '$module',
      '$message',
      '$sender',
      '$receiver',
      ...addressParts(icd.messages).map((part) => joinName('$address', part) ?? '$address.'),
      '$time',
      '$size',
      '$property.',
      '$hint',
      '$recognized',
      '$damaged',
    ],
    values: {
      ...Object.fromEntries(
        fields
          .filter((f) => f.kind === 'enum' || f.kind === 'yesNo')
          .map((f) => [f.path, f.kind === 'yesNo' ? yesNo : literals(f.values)]),
      ),
      $module: literals(icd.messages.map((m) => m.module)),
      $message: literals(icd.messages.map((m) => m.name)),
      $sender: literals(senders(icd.messages)),
      $receiver: literals(receivers(icd.messages)),
      $recognized: yesNo,
      $damaged: yesNo,
    },
  };
}

/** The start of the text value or of the name in which the caret is. */
function tokenStart(text: string, caret: number): number {
  let open = -1;
  for (let i = 0; i < caret; i++) {
    if (open >= 0) {
      if (text[i] === text[open]) open = -1;
    } else if (text[i] === '"' || text[i] === "'") open = i;
  }
  if (open >= 0) return open;
  let start = caret;
  while (start > 0 && tokenCharacter.test(text[start - 1])) start--;
  return start;
}

function tokenEnd(text: string, from: number, caret: number): number {
  if (text[from] === '"' || text[from] === "'") {
    const closing = text.indexOf(text[from], caret);
    return closing < 0 ? caret : closing + 1;
  }
  let end = caret;
  while (end < text.length && tokenCharacter.test(text[end])) end++;
  return end;
}

export function suggest(text: string, caret: number, { names, values }: Vocabulary): Suggestions {
  const from = tokenStart(text, caret);
  const to = tokenEnd(text, from, caret);
  const before = text.slice(0, from).trimEnd();
  const typed = text.slice(from, caret).replace(/^["']/, '').toLowerCase();
  const compared = /(\$?[\w.[\]]+)\s*(==|!=|>=|<=|~=|<|>)$/.exec(before);

  let candidates: string[];
  if (compared) candidates = values[compared[1].replace(/\[\d+\]/g, '[0]')] ?? [];
  else if (typed && (before === '' || /(&&|\|\||!|\()$/.test(before))) candidates = names;
  else return none;

  // Matches at the start come first.
  const position = (item: string) => item.replace(/^["']/, '').toLowerCase().indexOf(typed);
  const items = candidates
    .filter((c) => position(c) >= 0)
    .sort((a, b) => Math.min(position(a), 1) - Math.min(position(b), 1))
    .slice(0, maxItems);
  // Nothing to choose if the text is complete already, so that Enter adds the condition.
  return items.includes(text.slice(from, to)) ? none : { from, to, items };
}
