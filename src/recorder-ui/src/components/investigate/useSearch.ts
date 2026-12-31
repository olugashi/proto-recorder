import { useCallback, useEffect, useState } from 'react';
import { IssueError } from '../../api/client';
import { createSearch, deleteSearch, getSearch } from '../../api/investigate';
import type { Issue, SearchStatus } from '../../api/types';
import { failureText, issueText } from '../../model/issues';

export const searchPollMilliseconds = 300;

/** Why there is no search. `condition` is the index of a wrong condition. */
export interface SearchFailure {
  text: string;
  condition: number | null;
  issue: Issue | null;
}

interface State {
  key: string;
  status: SearchStatus | null;
  failure: SearchFailure | null;
}

const missing = (error: unknown) => error instanceof IssueError && error.issue.code === 'search-missing';

function toFailure(error: unknown): SearchFailure {
  const issue = error instanceof IssueError ? error.issue : null;
  const condition = issue?.parameters.condition;
  return { text: failureText(error), condition: condition === undefined ? null : Number(condition), issue };
}

/** The search for the conditions. The status is read until the search is done. */
export function useSearch(recordingId: string, conditions: string[]) {
  const [generation, setGeneration] = useState(0);
  const [state, setState] = useState<State | null>(null);
  const wanted = JSON.stringify(conditions);
  const key = `${generation} ${wanted}`;
  /** The server forgot the search. */
  const restart = useCallback(() => setGeneration((g) => g + 1), []);

  useEffect(() => {
    let ended = false;
    let id: string | null = null;
    let timer: ReturnType<typeof setTimeout>;
    const forget = (search: string) => void deleteSearch(search).catch(() => undefined);
    const show = (status: SearchStatus | null, failure: SearchFailure | null) => setState({ key, status, failure });

    const poll = async (last: SearchStatus) => {
      try {
        const status = await getSearch(last.id);
        if (ended) return;
        follow(status);
      } catch (error) {
        if (ended) return;
        if (missing(error)) return restart();
        // The next request may work again.
        show(last, toFailure(error));
        timer = setTimeout(() => void poll(last), searchPollMilliseconds);
      }
    };
    const follow = (status: SearchStatus) => {
      const problem = status.problem && { text: issueText(status.problem), condition: null, issue: status.problem };
      show(status, problem);
      if (!status.done && !problem) timer = setTimeout(() => void poll(status), searchPollMilliseconds);
    };

    createSearch(recordingId, JSON.parse(wanted) as string[]).then(
      (status) => {
        if (ended) return forget(status.id);
        id = status.id;
        follow(status);
      },
      (error) => {
        if (!ended) show(null, toFailure(error));
      },
    );
    return () => {
      ended = true;
      clearTimeout(timer);
      if (id !== null) forget(id);
    };
  }, [recordingId, wanted, key, restart]);

  // An answer for other conditions is not shown.
  const current = state?.key === key ? state : null;
  return { status: current?.status ?? null, failure: current?.failure ?? null, restart };
}
