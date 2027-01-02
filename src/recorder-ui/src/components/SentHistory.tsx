import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { useEffect, useState } from 'react';
import { getSent } from '../api/replay';
import type { SentEntry } from '../api/types';
import { formatCount, formatDateTime } from '../model/format';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import { SimpleTable } from './SimpleTable';

interface Props {
  /** The replay that runs now. It is not in the list. */
  current: string | null;
  /** The list is read again when this changes. */
  replay: string;
  onRecordings: () => void;
}

function result({ ended, planned, counts }: SentEntry): string {
  // The counts of a replay that never ended are those of some seconds before.
  if (ended === null) return texts.programStopped(formatCount(counts.accepted), formatCount(planned));
  const others = (['noReceiver', 'refused', 'notConfirmed'] as const)
    .filter((kind) => counts[kind] > 0)
    .map((kind) => texts.sentOther[kind](formatCount(counts[kind])));
  return [texts.sentArrived(formatCount(counts.accepted), formatCount(planned)), ...others].join(', ');
}

export function SentHistory({ current, replay, onRecordings }: Props) {
  const [entries, setEntries] = useState<SentEntry[] | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ended = false;
    getSent().then(
      (next) => {
        if (ended) return;
        setEntries(next.filter((entry) => entry.id !== current));
        setError(null);
      },
      (failure) => {
        if (!ended) setError(failureText(failure));
      },
    );
    return () => {
      ended = true;
    };
  }, [replay, current]);

  return (
    <>
      <Typography variant="subtitle1" component="h2" sx={{ fontWeight: 600 }}>
        {texts.sentBefore}
      </Typography>
      {error && <Alert severity="error">{error}</Alert>}
      {entries?.length === 0 && (
        <Box>
          <Typography gutterBottom>{texts.nothingSent}</Typography>
          <Button variant="outlined" onClick={onRecordings}>
            {texts.recordings}
          </Button>
        </Box>
      )}
      {entries && entries.length > 0 && (
        <SimpleTable
          label={texts.sentBefore}
          columns={[texts.columnTime, texts.columnRecording, texts.connection, texts.messagesCount]}
          rows={entries.map((entry) => ({
            key: entry.id,
            cells: [formatDateTime(entry.started), entry.source, entry.connection, result(entry)],
          }))}
        />
      )}
    </>
  );
}
