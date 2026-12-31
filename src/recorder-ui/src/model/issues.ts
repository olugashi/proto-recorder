import type { Issue } from '../api/types';
import { texts } from '../texts';

export function issueText({ code, parameters }: Issue): string {
  const template = texts.issues[code];
  if (!template) return texts.unknownIssue(code);
  return template.replace(/\{(\w+)\}/g, (all, key: string) => parameters[key] ?? all);
}
