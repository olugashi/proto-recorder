import { useEffect, useState } from 'react';
import { getMessage } from '../../api/investigate';
import type { MessageContent } from '../../api/types';
import { failureText } from '../../model/issues';

interface State {
  number: number;
  message: MessageContent | null;
  error: string | null;
}

/** The message with this number. The one before stays until the answer is there. */
export function useMessage(recordingId: string, number: number | null) {
  const [state, setState] = useState<State | null>(null);

  useEffect(() => {
    if (number === null) return;
    const request = new AbortController();
    getMessage(recordingId, number, request.signal).then(
      (message) => {
        if (!request.signal.aborted) setState({ number, message, error: null });
      },
      (failure) => {
        if (!request.signal.aborted) setState({ number, message: null, error: failureText(failure) });
      },
    );
    return () => request.abort();
  }, [recordingId, number]);

  return number === null ? null : state;
}
