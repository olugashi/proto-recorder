import { useEffect, useState } from 'react';
import { getRecorder } from '../api/recorder';
import { getReplay } from '../api/replay';
import type { RecorderStatus, ReplayStatus } from '../api/types';

export const pollMilliseconds = 500;

const recorderIdle = (status: RecorderStatus) => status.state === 'Stopped';
const replayIdle = (status: ReplayStatus) => status.state === 'Ended';

export const useRecorder = () => usePolled(getRecorder, recorderIdle);
export const useReplay = () => usePolled(getReplay, replayIdle);

/**
 * A status of the server. It is read again and again while something runs, one request after the other, and also until
 * the server answered once. Both arguments must not change.
 */
function usePolled<T>(get: () => Promise<T>, idle: (status: T) => boolean) {
  const [status, setStatus] = useState<T | null>(null);
  /** The last request failed. The status is the one before. */
  const [unanswered, setUnanswered] = useState(false);
  const active = status === null || !idle(status);

  useEffect(() => {
    if (!active) return;
    let ended = false;
    let timer: ReturnType<typeof setTimeout>;
    const poll = async () => {
      try {
        const next = await get();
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
  }, [active, get]);

  const update = (next: T) => {
    setStatus(next);
    setUnanswered(false);
  };

  return { status, unanswered, update };
}
