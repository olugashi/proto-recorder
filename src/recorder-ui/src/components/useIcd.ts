import { useCallback, useEffect, useState } from 'react';
import { getIcd, putIcd, type Identity } from '../api/client';
import type { Icd } from '../api/types';
import { failureText, issueText } from '../model/issues';
import { needsTrust } from '../model/packageFile';

export interface Failure {
  text: string;
  retry?: () => void;
}

type Question = { kind: 'trust' | 'identity'; file: File };

/** The current ICD, and how the user loads another one. */
export function useIcd() {
  const [icd, setIcd] = useState<Icd | null>(null);
  /** False until the server told whether an ICD is loaded. */
  const [known, setKnown] = useState(false);
  const [busy, setBusy] = useState(true);
  const [failure, setFailure] = useState<Failure | null>(null);
  const [question, setQuestion] = useState<Question | null>(null);

  const read = useCallback(async () => {
    setBusy(true);
    setFailure(null);
    try {
      setIcd(await getIcd());
      setKnown(true);
    } catch (error) {
      setFailure({ text: failureText(error), retry: () => void read() });
    } finally {
      setBusy(false);
    }
  }, []);

  useEffect(() => {
    void read();
  }, [read]);

  const upload = async (file: File, identity?: Identity) => {
    setQuestion(null);
    setBusy(true);
    setFailure(null);
    try {
      const result = await putIcd(file, identity);
      if ('icd' in result) {
        setIcd(result.icd);
        setKnown(true);
        return;
      }
      // The first question to the server can have failed. Now it answers, so ask again what is loaded.
      if (!known) {
        setIcd(await getIcd());
        setKnown(true);
      }
      if (result.issue.code === 'icd-identity-required') {
        setQuestion({ kind: 'identity', file });
      } else {
        setFailure({ text: issueText(result.issue) });
      }
    } catch (error) {
      setFailure({ text: failureText(error), retry: () => void upload(file, identity) });
    } finally {
      setBusy(false);
    }
  };

  const choose = async (file: File | undefined) => {
    if (!file || busy || question) return;
    if (await needsTrust(file)) setQuestion({ kind: 'trust', file });
    else await upload(file);
  };

  return {
    icd,
    known,
    busy,
    failure,
    question,
    choose,
    upload,
    closeFailure: () => setFailure(null),
    closeQuestion: () => setQuestion(null),
  };
}
