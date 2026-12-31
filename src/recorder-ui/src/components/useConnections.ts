import { useCallback, useEffect, useState } from 'react';
import { getConnections, getTransports } from '../api/recorder';
import type { Connection, Transport } from '../api/types';
import { failureText } from '../model/issues';

export interface Connections {
  transports: Transport[];
  connections: Connection[];
  /** False until the server answered once. */
  loaded: boolean;
  error: string | null;
  reload: () => Promise<void>;
}

export function useConnections(): Connections {
  const [data, setData] = useState<{ transports: Transport[]; connections: Connection[] } | null>(null);
  const [error, setError] = useState<string | null>(null);

  const reload = useCallback(async () => {
    try {
      const [transports, connections] = await Promise.all([getTransports(), getConnections()]);
      setData({ transports, connections });
      setError(null);
    } catch (failure) {
      setError(failureText(failure));
    }
  }, []);

  useEffect(() => {
    void reload();
  }, [reload]);

  return {
    transports: data?.transports ?? [],
    connections: data?.connections ?? [],
    loaded: data !== null,
    error,
    reload,
  };
}
