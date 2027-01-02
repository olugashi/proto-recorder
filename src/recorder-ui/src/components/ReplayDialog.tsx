import Delete from '@mui/icons-material/Delete';
import Send from '@mui/icons-material/Send';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import LinearProgress from '@mui/material/LinearProgress';
import MenuItem from '@mui/material/MenuItem';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useCallback, useEffect, useRef, useState } from 'react';
import { IssueError } from '../api/client';
import { prepareReplay, startReplay } from '../api/replay';
import type { Icd, ReplaySource, ReplayStatus, ReplaySummary } from '../api/types';
import { formatAddress, formatCount, formatSeconds } from '../model/format';
import { failureText } from '../model/issues';
import {
  countMessages,
  destination,
  includedGroups,
  plannedSeconds,
  timingOf,
  toReplacements,
  type AddressLine,
  type Speed,
} from '../model/replay';
import { texts } from '../texts';
import type { Connections } from './useConnections';

interface Props {
  source: ReplaySource;
  /** The ICD of the recording. */
  icd: Icd;
  connections: Connections;
  onConnections: () => void;
  onClose: () => void;
  onStarted: (status: ReplayStatus) => void;
}

const newLine: AddressLine = { typeName: null, parts: {} };

export function ReplayDialog({ source, icd, connections, onConnections, onClose, onStarted }: Props) {
  const single = source.number !== null;
  const [summary, setSummary] = useState<ReplaySummary | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [unrecognized, setUnrecognized] = useState(false);
  const [connectionId, setConnectionId] = useState('');
  const [speed, setSpeed] = useState<Speed>('recorded');
  const [factor, setFactor] = useState('2');
  const [rate, setRate] = useState('10');
  const [lines, setLines] = useState<AddressLine[] | null>(null);
  const request = useRef<AbortController | null>(null);
  const { reload } = connections;

  const prepare = useCallback(async () => {
    request.current?.abort();
    const current = (request.current = new AbortController());
    setSummary(null);
    try {
      const next = await prepareReplay(source, current.signal);
      if (!current.signal.aborted) setSummary(next);
    } catch (failure) {
      if (!current.signal.aborted) setError(failureText(failure, icd));
    }
  }, [source, icd]);

  // Closing the dialog also ends the counting on the server.
  useEffect(() => {
    void prepare();
    return () => request.current?.abort();
  }, [prepare]);
  useEffect(() => {
    void reload();
  }, [reload]);

  const includeUnrecognized = single || unrecognized;
  const groups = includedGroups(summary?.types ?? [], includeUnrecognized);
  const count = countMessages(groups);
  const unknown = summary?.types.find((g) => g.typeName === null)?.messages ?? 0;
  const targets = connections.connections.filter((c) => c.allowSending && c.kind === summary?.transportKind);
  const target = targets.find((c) => c.id === connectionId) ?? targets[0];
  const parts = connections.transports.find((t) => t.kind === summary?.transportKind)?.addressParts ?? [];
  const timing = timingOf(single ? 'recorded' : speed, factor, rate);
  const seconds = timing && plannedSeconds(groups, timing);
  const replacements = toReplacements(lines ?? []);
  const nameOf = (typeName: string | null) =>
    typeName === null ? texts.notInIcd : (icd.messages.find((m) => m.typeName === typeName)?.name ?? typeName);
  const blocker = !target
    ? texts.reasonNoConnection
    : count === 0
      ? texts.reasonNoMessage
      : timing
        ? null
        : texts.reasonSpeed;

  const changeLine = (index: number, next: AddressLine) =>
    setLines((old) => old && old.map((line, i) => (i === index ? next : line)));

  const send = async () => {
    if (!summary || !target || !timing) return;
    setBusy(true);
    setError(null);
    try {
      onStarted(
        await startReplay({
          summaryId: summary.id,
          connectionId: target.id,
          connectionName: target.name,
          connectionSettings: target.settings,
          messages: count,
          includeUnrecognized,
          timing,
          replacements,
        }),
      );
    } catch (failure) {
      setError(failureText(failure, icd));
      setBusy(false);
      // The connection can be another one than the user saw.
      void reload();
      if (failure instanceof IssueError && failure.issue.code === 'replay-summary-missing') void prepare();
    }
  };

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" aria-labelledby="replay-title">
      <DialogTitle id="replay-title">{texts.replayTitle}</DialogTitle>
      <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 2 }}>
        {!summary && !error && <LinearProgress aria-label={texts.counting} />}
        {summary && (
          <>
            <Typography variant="h5" component="p" role="status">
              {[texts.replayMessages(count), seconds === null ? '' : formatSeconds(seconds)].filter(Boolean).join(', ')}
            </Typography>
            <Table size="small" aria-label={texts.replayTable} sx={{ flexShrink: 0 }}>
              <TableHead>
                <TableRow>
                  <TableCell>{texts.message}</TableCell>
                  <TableCell align="right">{texts.columnCount}</TableCell>
                  <TableCell>{texts.sentTo}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {groups.map((group) => {
                  const { address, more } = destination(group, replacements, parts.map((p) => p.name));
                  return (
                    <TableRow key={group.typeName ?? ''}>
                      <TableCell component="th" scope="row">
                        {nameOf(group.typeName)}
                      </TableCell>
                      <TableCell align="right">{formatCount(group.messages)}</TableCell>
                      <TableCell sx={{ overflowWrap: 'anywhere' }}>
                        {formatAddress(address, parts)}
                        {more > 0 && ` ${texts.andMore(more)}`}
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
            {!single && unknown > 0 && (
              <FormControlLabel
                label={texts.includeUnrecognized(unknown)}
                control={<Checkbox checked={unrecognized} onChange={(e) => setUnrecognized(e.target.checked)} />}
              />
            )}

            {targets.length > 1 ? (
              <TextField select label={texts.sendConnection} value={target.id} onChange={(e) => setConnectionId(e.target.value)}>
                {targets.map((c) => (
                  <MenuItem key={c.id} value={c.id}>
                    {c.name}
                  </MenuItem>
                ))}
              </TextField>
            ) : target ? (
              <Typography>{texts.sendTo(target.name)}</Typography>
            ) : (
              connections.loaded && (
                <Alert severity="info" action={<Button onClick={onConnections}>{texts.connections}</Button>}>
                  {texts.noSendingConnection}
                </Alert>
              )
            )}

            {!single && (
              <Box sx={{ display: 'flex', gap: 2 }}>
                <TextField
                  select
                  label={texts.speed}
                  value={speed}
                  onChange={(e) => setSpeed(e.target.value as Speed)}
                  sx={{ flex: 1 }}
                >
                  {Object.entries(texts.speeds).map(([value, label]) => (
                    <MenuItem key={value} value={value}>
                      {label}
                    </MenuItem>
                  ))}
                </TextField>
                {(speed === 'scaled' || speed === 'rate') && (
                  <TextField
                    type="number"
                    label={speed === 'scaled' ? texts.times : texts.messagesPerSecond}
                    value={speed === 'scaled' ? factor : rate}
                    onChange={(e) => (speed === 'scaled' ? setFactor : setRate)(e.target.value)}
                    sx={{ width: 200 }}
                  />
                )}
              </Box>
            )}

            {lines === null ? (
              <Button sx={{ alignSelf: 'flex-start' }} disabled={parts.length === 0} onClick={() => setLines([newLine])}>
                {texts.otherAddresses}
              </Button>
            ) : (
              <>
                {lines.map((line, i) => (
                  <Box key={i} sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1 }}>
                    <TextField
                      select
                      label={texts.addressFor}
                      value={line.typeName ?? ''}
                      onChange={(e) => changeLine(i, { ...line, typeName: e.target.value || null })}
                      slotProps={{ select: { displayEmpty: true }, inputLabel: { shrink: true } }}
                      sx={{ width: 180 }}
                    >
                      <MenuItem value="">{texts.allMessages}</MenuItem>
                      {summary.types.flatMap(({ typeName }) =>
                        typeName === null
                          ? []
                          : [
                              <MenuItem key={typeName} value={typeName}>
                                {nameOf(typeName)}
                              </MenuItem>,
                            ],
                      )}
                    </TextField>
                    {parts.map((part) => (
                      <TextField
                        key={part.name}
                        label={part.label}
                        placeholder={texts.asRecorded}
                        value={line.parts[part.name] ?? ''}
                        onChange={(e) => changeLine(i, { ...line, parts: { ...line.parts, [part.name]: e.target.value } })}
                        slotProps={{ inputLabel: { shrink: true } }}
                        sx={{ flex: 1, minWidth: 140 }}
                      />
                    ))}
                    <IconButton aria-label={texts.removeLine(i + 1)} onClick={() => setLines(lines.filter((_, n) => n !== i))}>
                      <Delete fontSize="small" />
                    </IconButton>
                  </Box>
                ))}
                <Button sx={{ alignSelf: 'flex-start' }} onClick={() => setLines([...lines, newLine])}>
                  {texts.addAnother}
                </Button>
              </>
            )}
          </>
        )}
        {error && (
          <Alert severity="error" sx={{ flexShrink: 0 }}>
            {error}
          </Alert>
        )}
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, flexWrap: 'wrap', gap: 1 }}>
        {summary && blocker && target && (
          <Typography variant="body2" color="text.secondary" sx={{ flex: 1 }}>
            {blocker}
          </Typography>
        )}
        <Button onClick={onClose}>{texts.cancel}</Button>
        {summary && (
          <Button
            variant="contained"
            color="warning"
            startIcon={<Send />}
            disabled={!!blocker || busy}
            onClick={() => void send()}
          >
            {target
              ? texts.sendMessages(texts.replayMessages(count), target.name)
              : texts.sendNothing(texts.replayMessages(count))}
          </Button>
        )}
      </DialogActions>
    </Dialog>
  );
}
