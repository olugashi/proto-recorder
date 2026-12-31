import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { startRecording } from '../api/recorder';
import type { Connection, Icd, RecorderStatus } from '../api/types';
import { chosenMessages, toPlan } from '../model/choice';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import type { Connections } from './useConnections';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd;
  connections: Connections;
  connection: Connection | undefined;
  blocker: string | null;
  session: RecordSession;
  onStarted: (status: RecorderStatus) => void;
  onConnections: () => void;
}

export function StartForm({ icd, connections, connection, blocker, session, onStarted, onConnections }: Props) {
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

  const several = connections.connections.length > 1;
  return (
    <Box component="footer" sx={{ borderTop: 1, borderColor: 'divider', px: 1, py: 2 }}>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}
      <Box
        component="form"
        sx={{ display: 'flex', alignItems: 'center', gap: 2 }}
        onSubmit={(e) => {
          e.preventDefault();
          if (!blocker && !busy) void start();
        }}
      >
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography role="status" variant="body2">
            {texts.chosenCount(chosenMessages(icd, session.choice).length, icd.messages.length)}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
            {connection && blocker ? blocker : connection && !several && texts.fromConnection(connection.name)}
          </Typography>
        </Box>
        {several && (
          <TextField
            select
            label={texts.connection}
            value={connection?.id ?? ''}
            onChange={(e) => session.setConnectionId(e.target.value)}
            sx={{ width: 200 }}
          >
            {connections.connections.map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </TextField>
        )}
        {connection && (
          <>
            <TextField
              label={texts.recordingName}
              value={session.name}
              onChange={(e) => session.setName(e.target.value)}
              sx={{ width: 220 }}
            />
            <Button type="submit" variant="contained" size="large" disabled={!!blocker || busy} sx={{ flexShrink: 0 }}>
              {texts.startRecording}
            </Button>
          </>
        )}
        {!connection && connections.loaded && (
          <Button variant="contained" size="large" onClick={onConnections} sx={{ flexShrink: 0 }}>
            {texts.createConnection}
          </Button>
        )}
      </Box>
    </Box>
  );
}
