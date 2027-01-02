import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { controlReplay } from '../api/replay';
import type { Icd, ReplayStatus, Transport } from '../api/types';
import { durationSeconds, formatAddress, formatCount, formatSeconds } from '../model/format';
import { failureText, issueText } from '../model/issues';
import { percent } from '../model/replay';
import { texts } from '../texts';
import { Figure, Figures } from './Figure';
import { SentHistory } from './SentHistory';
import { SimpleTable } from './SimpleTable';

interface Props {
  icd: Icd | null;
  transports: Transport[];
  status: ReplayStatus | null;
  unanswered: boolean;
  onStatus: (status: ReplayStatus) => void;
  onOpen: (recordingId: string) => void;
  onRecordings: () => void;
}

/** One column: the current or last replay, then what was sent before. */
export function ReplayScreen({ status, unanswered, onRecordings, ...rest }: Props) {
  return (
    <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto' }}>
      <Box sx={{ maxWidth: 960, mx: 'auto', px: 2, py: 3, display: 'flex', flexDirection: 'column', gap: 2 }}>
        {unanswered && status?.state !== 'Ended' && <Alert severity="error">{texts.unreachable}</Alert>}
        {status && status.id !== null && <Current key={status.id} status={status} {...rest} />}
        {status && (
          <SentHistory
            current={status.state === 'Ended' ? null : status.id}
            replay={`${status.id} ${status.state === 'Ended'}`}
            onRecordings={onRecordings}
          />
        )}
      </Box>
    </Box>
  );
}

type CurrentProps = Pick<Props, 'icd' | 'transports' | 'onStatus' | 'onOpen'> & { status: ReplayStatus };

function Current({ icd, transports, status, onStatus, onOpen }: CurrentProps) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const { state, sent, planned, counts, problem, failures } = status;
  const ended = state === 'Ended';
  const behind = durationSeconds(status.behind);
  const parts = transports.flatMap((t) => t.addressParts);
  const nameOf = (typeName: string | null) =>
    typeName === null
      ? texts.notInIcd
      : (icd?.messages.find((m) => m.typeName === typeName)?.name ?? typeName.slice(typeName.lastIndexOf('.') + 1));

  const control = async (action: Parameters<typeof controlReplay>[0]) => {
    setBusy(true);
    setError(null);
    try {
      onStatus(await controlReplay(action));
    } catch (failure) {
      setError(failureText(failure, icd));
    } finally {
      setBusy(false);
    }
  };
  const button = (action: Parameters<typeof controlReplay>[0], label: string) => (
    <Button variant="outlined" disabled={busy || state === 'Stopping'} onClick={() => void control(action)}>
      {label}
    </Button>
  );

  return (
    <>
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
        <Box sx={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere' }}>
          <Typography variant="h6" component="h2">
            {status.recordingName || status.recordingId}
          </Typography>
          <Typography color="text.secondary">{texts.toConnection(status.connection)}</Typography>
        </Box>
        {!ended && (
          <>
            {state === 'Paused' ? button('continue', texts.resume) : button('pause', texts.pause)}
            {state === 'Paused' && button('next', texts.sendNext)}
            {button('stop', texts.stop)}
          </>
        )}
      </Box>

      {ended && (
        <Alert severity={counts.accepted === planned && !problem ? 'success' : 'info'} role="status">
          {counts.accepted === planned
            ? texts.allSent(planned)
            : sent === planned
              ? texts.someArrived(counts.accepted, planned)
              : texts.stoppedAfter(formatCount(sent), formatCount(planned))}
          {status.late > 0 && ` ${texts.late(status.late)}`}
        </Alert>
      )}
      {problem && (
        <Alert severity="error">
          {problem.code === 'replay-connection-lost' ? texts.connectionBroke(counts.notConfirmed, ended) : issueText(problem, icd)}
        </Alert>
      )}
      {error && <Alert severity="error">{error}</Alert>}

      <div>
        <LinearProgress variant="determinate" value={percent(sent, planned)} aria-label={texts.progress} />
        <Typography variant="body2">{texts.sentOf(formatCount(sent), formatCount(planned))}</Typography>
        {!ended && durationSeconds(status.nextIn) > 2 && (
          <Typography variant="body2" color="text.secondary">
            {texts.nextMessage(nameOf(status.next), formatSeconds(durationSeconds(status.nextIn)))}
          </Typography>
        )}
      </div>
      {!ended && behind > 0 && (
        <Alert severity="warning">{texts.behind(behind.toFixed(behind < 1 ? 2 : 1))}</Alert>
      )}

      <Figures>
        <Figure label={texts.arrived} value={formatCount(counts.accepted)} />
        {counts.noReceiver > 0 && <Figure label={texts.results.NoReceiver} value={formatCount(counts.noReceiver)} />}
        {counts.refused > 0 && <Figure label={texts.results.Refused} value={formatCount(counts.refused)} />}
        {counts.notConfirmed > 0 && <Figure label={texts.results.NotConfirmed} value={formatCount(counts.notConfirmed)} />}
      </Figures>

      {failures.length > 0 && (
        <SimpleTable
          label={texts.failures}
          columns={[texts.message, texts.address, texts.whatHappened, texts.reason, texts.columnCount]}
          rows={failures.map((f, i) => ({
            key: String(i),
            cells: [
              nameOf(f.typeName),
              formatAddress(f.address, parts),
              texts.results[f.status],
              f.reason,
              formatCount(f.messages),
            ],
          }))}
        />
      )}
      {ended && (
        <Box>
          <Button variant="contained" onClick={() => onOpen(status.recordingId)}>
            {texts.openRecording}
          </Button>
        </Box>
      )}
    </>
  );
}
