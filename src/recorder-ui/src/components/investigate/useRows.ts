import { useCallback, useEffect, useRef, useState } from 'react';
import { IssueError } from '../../api/client';
import { getRows } from '../../api/investigate';
import type { Row } from '../../api/types';
import { failureText } from '../../model/issues';
import { blockLength, blocksFor, blockSize } from '../../model/rows';

interface Block {
  rows: Row[];
  /** The number of matches when it was asked for. */
  matches: number;
}

interface Cache {
  key: string;
  blocks: Map<number, Block>;
  pending: Map<number, AbortController>;
}

const emptyCache = (key: string): Cache => ({ key, blocks: new Map(), pending: new Map() });

/** The rows from `first` to before `end`, loaded in blocks and kept while the search and the columns are the same. */
export function useRows(
  search: string,
  matches: number,
  columns: string[],
  first: number,
  end: number,
  onMissing: () => void,
) {
  const key = JSON.stringify([search, columns]);
  const cache = useRef(emptyCache(key));
  const [loaded, setLoaded] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [from, to] = [Math.max(0, first), Math.min(end, matches)];

  useEffect(() => {
    if (cache.current.key !== key) {
      cache.current.pending.forEach((request) => request.abort());
      cache.current = emptyCache(key);
      setError(null);
    }
    const { blocks, pending } = cache.current;
    const visible = blocksFor(from, to);
    pending.forEach((request, block) => {
      if (visible.includes(block)) return;
      request.abort();
      pending.delete(block);
    });
    for (const block of visible) {
      const old = blocks.get(block);
      const complete = old && (old.rows.length >= blockLength(block, matches) || old.matches === matches);
      if (complete || pending.has(block)) continue;
      const request = new AbortController();
      pending.set(block, request);
      getRows(search, block * blockSize, blockSize, JSON.parse(key)[1] as string[], request.signal)
        .then(
          ({ rows }) => {
            if (request.signal.aborted) return;
            blocks.set(block, { rows, matches });
            setError(null);
          },
          (failure) => {
            if (request.signal.aborted) return;
            if (failure instanceof IssueError && failure.issue.code === 'search-missing') return onMissing();
            blocks.set(block, { rows: old?.rows ?? [], matches });
            setError(failureText(failure));
          },
        )
        .finally(() => {
          if (request.signal.aborted) return;
          pending.delete(block);
          setLoaded((n) => n + 1);
        });
    }
  }, [search, key, matches, from, to, loaded, onMissing]);

  useEffect(
    () => () => {
      cache.current.pending.forEach((request) => request.abort());
      cache.current.pending.clear();
    },
    [],
  );

  const rowAt = useCallback(
    (index: number) =>
      cache.current.key === key
        ? cache.current.blocks.get(Math.floor(index / blockSize))?.rows[index % blockSize]
        : undefined,
    [key],
  );
  return { rowAt, error };
}
