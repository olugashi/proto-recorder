import { useEffect, useState } from 'react';
import type { Icd } from '../api/types';
import { emptyChoice, prune, type Choice } from '../model/choice';
import { useFilterChecks } from './useFilterChecks';
import { useListView } from './useListView';

/** What the user entered on the Record screen. It stays when the user changes the screen. */
export function useRecordSession(icd: Icd | null) {
  const [choice, setChoice] = useState<Choice>(emptyChoice);
  const [connectionId, setConnectionId] = useState('');
  const [name, setName] = useState('');
  /** The ID of an ended recording that the user does not want to see any more. */
  const [dismissed, setDismissed] = useState<string | null>(null);
  const view = useListView();
  const wrongFilters = useFilterChecks(choice, icd);

  useEffect(() => {
    if (icd) setChoice((old) => prune(old, icd));
  }, [icd]);

  return {
    choice,
    setChoice,
    connectionId,
    setConnectionId,
    name,
    setName,
    dismissed,
    setDismissed,
    view,
    wrongFilters,
  };
}

export type RecordSession = ReturnType<typeof useRecordSession>;
