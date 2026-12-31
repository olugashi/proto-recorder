import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { startRecording } from '../api/recorder';
import type { Connection, Icd, RecorderStatus } from '../api/types';
import { toPlan } from '../model/choice';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd | null;
  connections: Connection[];
  connection: Connection | undefined;
  blocker: string | null;
  session: RecordSession;
  onStarted: (status: RecorderStatus) => void;
}

export function StartForm({ icd, connections, connection, blocker, session, onStarted }: Props) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const start = async () => {
    if (!connection) return;
    setBusy(true);
    setError(null);
    try {
      const status = await startRecording(session.name, connection.id, toPlan(icd, session.choice));
      session.setName('');
      onStarted(status);
    } catch (failure) {
      setError(failureText(failure, icd));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Box
      component="form"
      sx={{ maxWidth: 480, display: 'flex', flexDirection: 'column', gap: 2 }}
      onSubmit={(e) => {
        e.preventDefault();
        if (!blocker && !busy) void start();
      }}
    >
      <TextField
        select
        label={texts.connection}
        value={connection?.id ?? ''}
        disabled={connections.length === 0}
        onChange={(e) => session.setConnectionId(e.target.value)}
      >
        {connections.map((c) => (
          <MenuItem key={c.id} value={c.id}>
            {c.name}
          </MenuItem>
        ))}
      </TextField>
      <TextField
        label={texts.recordingName}
        helperText={texts.recordingNameHelp}
        value={session.name}
        onChange={(e) => session.setName(e.target.value)}
      />
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
        <Button type="submit" variant="contained" disabled={!!blocker || busy} sx={{ flexShrink: 0 }}>
          {texts.startRecording}
        </Button>
        {blocker && (
          <Typography role="status" variant="body2">
            {blocker}
          </Typography>
        )}
      </Box>
      {error && <Alert severity="error">{error}</Alert>}
    </Box>
  );
}
