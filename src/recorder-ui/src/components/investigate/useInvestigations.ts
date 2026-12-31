import { useState } from 'react';

/** What the user chose for a recording. It stays while the program is open. */
export interface Investigation {
  conditions: string[];
  /** Field paths, and `#number` and `#size`. */
  columns: string[];
}

export type Change = (old: Investigation) => Investigation;

const empty: Investigation = { conditions: [], columns: [] };

export function useInvestigations() {
  const [all, setAll] = useState<Readonly<Record<string, Investigation>>>({});
  return {
    of: (id: string) => all[id] ?? empty,
    change: (id: string, change: Change) => setAll((old) => ({ ...old, [id]: change(old[id] ?? empty) })),
  };
}
