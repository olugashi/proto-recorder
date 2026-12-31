import { useEffect, useState } from 'react';
import { getRecorder } from '../api/recorder';
import type { RecorderStatus } from '../api/types';

export const pollMilliseconds = 500;

/**
 * The status of the recorder. It is read again and again while a recording runs, one request after the other, and also
 * until the server answered once.
 */
export function useRecorder() {
  const [status, setStatus] = useState<RecorderStatus | null>(null);
  /** The last request failed. The status is the one before. */
  const [unanswered, setUnanswered] = useState(false);
  const active = status?.state !== 'Stopped';

  useEffect(() => {
    if (!active) return;
    let ended = false;
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      try {
        const next = await getRecorder();
        if (ended) return;
        setStatus(next);
        setUnanswered(false);
      } catch {
        if (ended) return;
        setUnanswered(true);
      }
      timer = setTimeout(() => void poll(), pollMilliseconds);
    };
    void poll();
    return () => {
      ended = true;
      clearTimeout(timer);
    };
  }, [active]);

  const update = (next: RecorderStatus) => {
    setStatus(next);
    setUnanswered(false);
  };

  return { status, unanswered, update };
}
