import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import { useRef, useState } from 'react';
import { loadAddresses } from '../api/recorder';
import type { Connection, Icd } from '../api/types';
import { failureText } from '../model/issues';
import { texts } from '../texts';

interface Result {
  severity: 'success' | 'warning' | 'error';
  text: string;
}

/** Takes the addresses of the messages from a configuration file into the connection. */
export function useLoadAddresses(icd: Icd, connection: Connection | undefined, reload: () => Promise<void>) {
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Result | null>(null);

  const load = async (file: File | undefined) => {
    if (!file || !connection) return;
    setBusy(true);
    setResult(null);
    try {
      const { name, addresses } = await loadAddresses(connection.id, file);
      await reload();
      const known = new Set(icd.messages.map((m) => m.typeName));
      const types = Object.keys(addresses ?? {});
      const unknown = types.filter((type) => !known.has(type));
      setResult({
        severity: unknown.length > 0 ? 'warning' : 'success',
        text: [
          texts.addressesLoaded(types.length - unknown.length, name),
          ...(unknown.length > 0 ? [texts.addressesUnknown(unknown)] : []),
        ].join(' '),
      });
    } catch (failure) {
      setResult({ severity: 'error', text: failureText(failure) });
    } finally {
      setBusy(false);
    }
  };

  return {
    button: (
      <>
        <input
          ref={input}
          type="file"
          accept=".json"
          hidden
          aria-label={texts.loadAddresses}
          onChange={(e) => {
            void load(e.target.files?.[0]);
            e.target.value = '';
          }}
        />
        <Button disabled={busy} onClick={() => input.current?.click()}>
          {texts.loadAddresses}
        </Button>
      </>
    ),
    message: result && (
      <Alert severity={result.severity} onClose={() => setResult(null)} sx={{ mx: 1, mt: 1, overflowWrap: 'anywhere' }}>
        {result.text}
      </Alert>
    ),
  };
}
