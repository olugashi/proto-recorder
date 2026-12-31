import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import { useEffect } from 'react';
import type { Icd, RecorderStatus } from '../api/types';
import { fromPlan, startBlocker } from '../model/choice';
import { ChoicePanel } from './ChoicePanel';
import { RecordingView } from './RecordingView';
import { StartForm } from './StartForm';
import type { Connections } from './useConnections';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd | null;
  connections: Connections;
  session: RecordSession;
  status: RecorderStatus | null;
  unanswered: boolean;
  onStatus: (status: RecorderStatus) => void;
  onShowRecordings: () => void;
}

export function RecordScreen({ icd, connections, session, status, unanswered, onStatus, onShowRecordings }: Props) {
  const { reload } = connections;
  useEffect(() => {
    void reload();
  }, [reload]);

  const connection =
    connections.connections.find((c) => c.id === session.connectionId) ?? connections.connections[0];
  const transport =
    connections.transports.find((t) => t.kind === connection?.kind) ?? connections.transports[0];
  const parts = transport?.addressParts ?? [];
  const running = status !== null && status.state !== 'Stopped';
  const shown = status !== null && status.id !== null && (running || status.id !== session.dismissed);

  // The page may have been loaded again during the recording, so what is recorded comes from the server.
  const recording = running && status.plan ? { ...session, choice: fromPlan(status.plan, icd) } : session;

  return (
    <>
      <ChoicePanel icd={icd} parts={parts} session={recording} locked={running} />
      <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto', p: 3 }}>
        {connections.error && (
          <Alert severity="error" sx={{ mb: 2 }}>
            {connections.error}
          </Alert>
        )}
        {shown ? (
          <RecordingView
            key={status.id}
            icd={icd}
            parts={parts}
            status={status}
            unanswered={unanswered}
            onStopped={onStatus}
            onShowRecordings={onShowRecordings}
            onNew={() => session.setDismissed(status.id)}
          />
        ) : (
          <StartForm
            icd={icd}
            connections={connections.connections}
            connection={connection}
            blocker={startBlocker(icd, !!connection, session.choice, parts, new Set(session.wrongFilters.keys()))}
            session={session}
            onStarted={onStatus}
          />
        )}
      </Box>
    </>
  );
}
