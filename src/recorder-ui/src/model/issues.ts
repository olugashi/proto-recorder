import { IssueError, ServerUnreachable, UnexpectedStatus } from '../api/client';
import type { Icd, Issue } from '../api/types';
import { texts } from '../texts';

/** A message is named by its type in an issue. The user knows its short name. */
export function issueText({ code, parameters }: Issue, icd?: Icd | null): string {
  const message = icd?.messages.find((m) => m.typeName === parameters.message)?.name;
  const template =
    code === 'filter-invalid' ? texts.filterProblems[parameters.problem] : texts.issues[code];
  if (!template) return texts.unknownIssue(code);
  const values: Record<string, string> = message ? { ...parameters, message } : parameters;
  return template.replace(/\{(\w+)\}/g, (all, key: string) => values[key] ?? all);
}

export function failureText(error: unknown, icd?: Icd | null): string {
  if (error instanceof IssueError) return issueText(error.issue, icd);
  if (error instanceof ServerUnreachable) return texts.unreachable;
  if (error instanceof UnexpectedStatus) return texts.unexpectedStatus(error.status);
  return String(error);
}
