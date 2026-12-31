import { useEffect, useRef, useState } from 'react';
import { IssueError } from '../api/client';
import { checkFilter } from '../api/recorder';
import type { Icd, Issue } from '../api/types';
import { filterOf, type Choice } from '../model/choice';

export const checkDelayMilliseconds = 400;

interface Result {
  text: string;
  issue: Issue | null;
}

/** Asks the server about each filter shortly after it was typed. Returns the wrong ones. */
export function useFilterChecks(choice: Choice, icd: Icd | null): ReadonlyMap<string, Issue> {
  const [results, setResults] = useState<ReadonlyMap<string, Result>>(new Map());
  const asked = useRef(new Map<string, { text: string; timer: ReturnType<typeof setTimeout> }>());

  // Another ICD can have other fields.
  useEffect(() => {
    setResults(new Map());
    const pending = asked.current;
    return () => {
      pending.forEach(({ timer }) => clearTimeout(timer));
      pending.clear();
    };
  }, [icd]);

  useEffect(() => {
    if (!icd) return;
    for (const typeName of Object.keys(choice.filters)) {
      const text = filterOf(choice, typeName);
      const last = asked.current.get(typeName);
      if (text === null || last?.text === text) continue;
      clearTimeout(last?.timer);
      const timer = setTimeout(async () => {
        let issue: Issue | null = null;
        try {
          await checkFilter(typeName, text);
        } catch (error) {
          // Without an answer the start checks the filter.
          if (!(error instanceof IssueError)) return;
          issue = error.issue;
        }
        setResults((old) => new Map(old).set(typeName, { text, issue }));
      }, checkDelayMilliseconds);
      asked.current.set(typeName, { text, timer });
    }
  }, [choice, icd]);

  const wrong = new Map<string, Issue>();
  results.forEach(({ text, issue }, typeName) => {
    if (issue && filterOf(choice, typeName) === text) wrong.set(typeName, issue);
  });
  return wrong;
}
