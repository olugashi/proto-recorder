import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Paper from '@mui/material/Paper';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { stopRecording } from '../api/recorder';
import type { AddressPart, Gap, Icd, RecorderStatus } from '../api/types';
import { describeCondition, splitConditions } from '../model/condition';
import { formatAddress, formatCount, formatDuration, formatRate, formatSize, formatTime } from '../model/format';
import { failureText, issueText } from '../model/issues';
import { tableRows } from '../model/table';
import { gapDurationText } from '../model/gap';
import { texts } from '../texts';

const shownGaps = 5;

interface Props {
  icd: Icd | null;
  parts: AddressPart[];
  status: RecorderStatus;
  unanswered: boolean;
  onStopped: (status: RecorderStatus) => void;
  onOpen: (id: string) => void;
  onNew: () => void;
}

function Figure({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <Typography component="dt" variant="caption" color="text.secondary">
        {label}
      </Typography>
      <Typography component="dd" variant="h6" sx={{ m: 0, fontVariantNumeric: 'tabular-nums' }}>
        {value}
      </Typography>
    </div>
  );
}

function gapText(gap: Gap): string {
  const { from, lost, kind } = gap;
  const duration = gapDurationText(gap);
  return [
    formatTime(from),
    texts.gapReasons[kind],
    duration && texts.gapDuration(duration),
    lost > 0 ? texts.lost(lost) : '',
  ]
    .filter(Boolean)
    .join(', ');
}

export function RecordingView(props: Props) {
  const { icd, parts, status, unanswered } = props;
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const running = status.state !== 'Stopped';
  const filtered = status.rejected > 0 || (status.plan?.messages.some((m) => m.filter !== null) ?? false);
  const rows = tableRows(icd, status.types, status.plan?.messages.map((m) => m.typeName) ?? []);
  const conditionsOf = (typeName: string | null) =>
    splitConditions(status.plan?.messages.find((m) => m.typeName === typeName)?.filter ?? '');
  const others = status.plan?.otherAddresses ?? [];

  const stop = async () => {
    setBusy(true);
    setError(null);
    try {
      props.onStopped(await stopRecording());
    } catch (failure) {
      setError(failureText(failure));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 2, py: 3 }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
        <Typography variant="h6" component="h2" sx={{ flex: 1, overflowWrap: 'anywhere' }}>
          {status.name}
        </Typography>
        {running && (
          <Button variant="contained" color="error" disabled={busy || status.state === 'Stopping'} onClick={() => void stop()}>
            {busy || status.state === 'Stopping' ? texts.stopping : texts.stop}
          </Button>
        )}
      </Box>

      {!running &&
        (status.problem ? (
          <Alert severity="error">{issueText(status.problem, icd)}</Alert>
        ) : (
          <Alert severity="success" role="status">
            {texts.stored}
          </Alert>
        ))}
      {error && <Alert severity="error">{error}</Alert>}
      {running && unanswered && <Alert severity="error">{texts.unreachable}</Alert>}
      {running && !status.connected && <Alert severity="warning">{texts.connectionLost}</Alert>}
      {running &&
        status.waitingFor.map((address, i) => (
          <Alert key={i} severity="info" role="status">
            {texts.waitingFor(formatAddress(address, parts))}
          </Alert>
        ))}
      {status.gapCount > 0 && (
        <Alert severity="warning">
          {texts.gapCount(status.gapCount)}
          <Box component="ul" aria-label={texts.latestGaps} sx={{ m: 0, pl: 2 }}>
            {status.gaps
              .slice(-shownGaps)
              .reverse()
              .map((gap, i) => (
                <li key={i}>{gapText(gap)}</li>
              ))}
          </Box>
        </Alert>
      )}

      <Box component="dl" sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 5, rowGap: 1, m: 0 }}>
        <Figure label={texts.duration} value={formatDuration(status.duration)} />
        <Figure label={texts.messagesCount} value={formatCount(status.messages)} />
        <Figure label={texts.size} value={formatSize(status.fileSize)} />
        {filtered && <Figure label={texts.rejected} value={formatCount(status.rejected)} />}
      </Box>

      <TableContainer component={Paper} variant="outlined">
        <Table size="small" aria-label={texts.recordedMessages}>
          <TableHead>
            <TableRow>
              <TableCell>{texts.message}</TableCell>
              <TableCell align="right">{texts.messagesCount}</TableCell>
              {running && <TableCell align="right">{texts.perSecond}</TableCell>}
              <TableCell align="right">{texts.size}</TableCell>
              {filtered && <TableCell align="right">{texts.rejected}</TableCell>}
            </TableRow>
          </TableHead>
          <TableBody sx={{ fontVariantNumeric: 'tabular-nums', '& td': { fontVariantNumeric: 'inherit' } }}>
            {rows.map((row) => (
              <TableRow key={row.typeName ?? ''}>
                <TableCell component="th" scope="row">
                  {row.name}
                  {conditionsOf(row.typeName).length > 0 && (
                    <Typography variant="caption" color="text.secondary" component="div" sx={{ overflowWrap: 'anywhere' }}>
                      {texts.recordedWhen(conditionsOf(row.typeName).map(describeCondition).join(', '))}
                    </Typography>
                  )}
                </TableCell>
                <TableCell align="right">{formatCount(row.messages)}</TableCell>
                {running && <TableCell align="right">{formatRate(row.rate)}</TableCell>}
                <TableCell align="right">{formatSize(row.bytes)}</TableCell>
                {filtered && <TableCell align="right">{formatCount(row.rejected)}</TableCell>}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </TableContainer>
      {others.length > 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ overflowWrap: 'anywhere' }}>
          {texts.alsoRecorded(others.map((address) => formatAddress(address, parts)).join(' · '))}
        </Typography>
      )}

      {!running && (
        <Box sx={{ display: 'flex', gap: 1 }}>
          <Button variant="contained" onClick={() => status.id && props.onOpen(status.id)}>
            {texts.openRecording}
          </Button>
          <Button variant="outlined" onClick={props.onNew}>
            {texts.newRecording}
          </Button>
        </Box>
      )}
    </Box>
  );
}
