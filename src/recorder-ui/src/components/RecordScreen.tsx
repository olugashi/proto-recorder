import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import { useEffect, useMemo } from 'react';
import type { Icd, RecorderStatus } from '../api/types';
import { startBlocker } from '../model/choice';
import { withAddresses } from '../model/messages';
import { ChoicePanel } from './ChoicePanel';
import { NoIcd } from './NoIcd';
import { RecordingView } from './RecordingView';
import { StartForm } from './StartForm';
import type { Connections } from './useConnections';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd | null;
  known: boolean;
  busy: boolean;
  connections: Connections;
  session: RecordSession;
  status: RecorderStatus | null;
  unanswered: boolean;
  onStatus: (status: RecorderStatus) => void;
  onOpen: (recordingId: string) => void;
  onConnections: () => void;
  onLoad: () => void;
}

/** One column: first what to record with the start below it, then the recording in its place. */
export function RecordScreen(props: Props) {
  const { connections, session, status } = props;
  const { reload } = connections;
  useEffect(() => {
    void reload();
  }, [reload]);

  const connection =
    connections.connections.find((c) => c.id === session.connectionId) ?? connections.connections[0];
  const transport =
    connections.transports.find((t) => t.kind === connection?.kind) ?? connections.transports[0];
  const icd = useMemo(
    () => props.icd && withAddresses(props.icd, connection?.addresses),
    [props.icd, connection?.addresses],
  );
  const parts = transport?.addressParts ?? [];
  const running = status !== null && status.state !== 'Stopped';
  const shown = status !== null && status.id !== null && (running || status.id !== session.dismissed);

  if (!shown && !icd) return props.known ? <NoIcd busy={props.busy} onLoad={props.onLoad} /> : null;

  return (
    <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto', display: 'flex' }}>
      <Box sx={{ width: '100%', maxWidth: 960, mx: 'auto', px: 2, display: 'flex', flexDirection: 'column', minHeight: 0 }}>
        {connections.error && (
          <Alert severity="error" sx={{ mt: 2 }}>
            {connections.error}
          </Alert>
        )}
        {shown ? (
          <RecordingView
            key={status.id}
            icd={icd}
            parts={parts}
            status={status}
            unanswered={props.unanswered}
            onStopped={props.onStatus}
            onOpen={props.onOpen}
            onNew={() => session.setDismissed(status.id)}
          />
        ) : (
          icd && (
            <>
              <ChoicePanel
                icd={icd}
                parts={parts}
                session={session}
                addressesTo={connection && transport?.features.includes('ReadsAddresses') ? connection : null}
                onAddresses={reload}
                canSend={connections.connections.some((c) => c.allowSending)}
              />
              <StartForm
                icd={icd}
                connections={connections}
                connection={connection}
                blocker={startBlocker(icd, !!connection, session.choice, parts, new Set(session.wrongFilters.keys()))}
                session={session}
                onStarted={props.onStatus}
                onConnections={props.onConnections}
              />
            </>
          )
        )}
      </Box>
    </Box>
  );
}
