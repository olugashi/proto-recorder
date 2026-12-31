import { useEffect, useState } from 'react';
import { IssueError } from '../../api/client';
import { getTimeline } from '../../api/investigate';
import type { SearchStatus, Timeline } from '../../api/types';

export const bucketCount = 200;

/** Read at the start of a search, at its end, and ten times in between. The one before stays until the answer is there. */
export function useTimeline(status: SearchStatus | null, onMissing: () => void) {
  const [timeline, setTimeline] = useState<Timeline | null>(null);
  const search = status?.id;
  const step = status && !status.done && status.total > 0 ? Math.floor((status.scanned / status.total) * 10) : 10;

  useEffect(() => {
    if (!search) return;
    let ended = false;
    getTimeline(search, bucketCount).then(
      (next) => {
        if (!ended) setTimeline(next);
      },
      (error) => {
        if (!ended && error instanceof IssueError && error.issue.code === 'search-missing') onMissing();
      },
    );
    return () => {
      ended = true;
    };
  }, [search, step, onMissing]);

  return timeline;
}
