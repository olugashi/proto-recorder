import ArrowBack from '@mui/icons-material/ArrowBack';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Typography from '@mui/material/Typography';
import { useCallback, useEffect, useMemo, useState } from 'react';
import { getPosition, getRecording } from '../../api/investigate';
import type { Icd, OpenRecording, ReplaySource } from '../../api/types';
import { timeCondition, withCondition } from '../../model/condition';
import { formatDateTime, formatSeconds, secondsBetween } from '../../model/format';
import { failureText } from '../../model/issues';
import { fieldPaths } from '../../model/paths';
import { texts } from '../../texts';
import { Centered } from '../Centered';
import { RecordingMarks } from '../RecordingMarks';
import { Details } from './Details';
import { FilterBar } from './FilterBar';
import { MessageTable, type Selection } from './MessageTable';
import { TimeLine } from './TimeLine';
import type { Change, Investigation } from './useInvestigations';
import { useMessage } from './useMessage';
import { useSearch } from './useSearch';
import { useTimeline } from './useTimeline';

interface Props {
  id: string;
  investigation: Investigation;
  onChange: (change: Change) => void;
  onBack: () => void;
  /** The ICD is the one of the recording. */
  onReplay: (source: ReplaySource, icd: Icd) => void;
}

export function InvestigateScreen({ id, investigation, onChange, onBack, onReplay }: Props) {
  const [open, setOpen] = useState<OpenRecording | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ended = false;
    getRecording(id).then(
      (next) => {
        if (!ended) setOpen(next);
      },
      (failure) => {
        if (!ended) setError(failureText(failure));
      },
    );
    return () => {
      ended = true;
    };
  }, [id]);

  const back = (
    <Button startIcon={<ArrowBack />} onClick={onBack}>
      {texts.recordings}
    </Button>
  );

  if (error)
    return (
      <Centered>
        <Typography role="alert" gutterBottom>
          {error}
        </Typography>
        {back}
      </Centered>
    );
  if (!open)
    return (
      <Box sx={{ flex: 1 }}>
        <LinearProgress aria-label={texts.loading} />
      </Box>
    );
  return (
    <Recorded id={id} open={open} back={back} investigation={investigation} onChange={onChange} onReplay={onReplay} />
  );
}

interface RecordedProps extends Pick<Props, 'id' | 'investigation' | 'onChange' | 'onReplay'> {
  open: OpenRecording;
  back: React.ReactNode;
}

const firstMessage: Selection = { index: 0, number: null };

function Recorded({ id, open, back, investigation, onChange, onReplay }: RecordedProps) {
  const { recording, icd, types, gaps } = open;
  const { conditions, columns } = investigation;
  const fields = useMemo(() => fieldPaths(icd, types), [icd, types]);
  const [selected, setSelected] = useState(firstMessage);
  const [jump, setJump] = useState<{ index: number } | null>(null);
  const { status, failure, restart } = useSearch(id, conditions);
  const timeline = useTimeline(status, restart);
  const matches = status?.matches ?? 0;
  const state = useMessage(id, status && matches === 0 ? null : selected.number);

  const changeConditions = useCallback(
    (change: (old: string[]) => string[]) => {
      // The indexes are those of the old matches, so the first message of the new ones is selected.
      setSelected((old) => ({ index: 0, number: old.number }));
      setJump({ index: 0 });
      onChange((old) => ({ ...old, conditions: change(old.conditions) }));
    },
    [onChange],
  );
  const setColumns = (next: string[]) => onChange((old) => ({ ...old, columns: next }));

  const search = status?.id;
  const jumpTo = async (time: string) => {
    if (!search) return;
    try {
      const { index } = await getPosition(search, time);
      const at = Math.min(index, matches - 1);
      if (at < 0) return;
      setJump({ index: at });
      setSelected((old) => ({ index: at, number: old.number }));
    } catch {
      restart();
    }
  };

  const empty = recording.messages === 0;
  const noMatch = status?.done && matches === 0 && !empty;

  return (
    <Box sx={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', columnGap: 2, px: 1, py: 0.5 }}>
        {back}
        <Typography variant="subtitle1" component="h2" sx={{ fontWeight: 600 }}>
          {recording.name || recording.id}
        </Typography>
        {[
          `${recording.icdName} ${recording.icdVersion}`,
          formatDateTime(recording.started),
          formatSeconds(secondsBetween(recording.started, recording.ended)),
        ].map((detail) => (
          <Typography key={detail} variant="body2" color="text.secondary">
            {detail}
          </Typography>
        ))}
        <RecordingMarks recording={recording} current={false} />
        <Button
          variant="outlined"
          sx={{ ml: 'auto' }}
          disabled={!status?.done || !!status.problem || matches === 0}
          onClick={() => onReplay({ recordingId: id, conditions, number: null }, icd)}
        >
          {texts.replayButton}
        </Button>
      </Box>
      {empty ? (
        <Centered>
          <Typography>{texts.emptyRecording}</Typography>
        </Centered>
      ) : (
        <>
          <FilterBar
            recordingId={id}
            icd={icd}
            types={types}
            fields={fields}
            range={{ from: recording.started, to: recording.ended }}
            conditions={conditions}
            status={status}
            failure={failure}
            onChange={changeConditions}
          />
          <Box sx={{ px: 2 }}>
            <TimeLine
              timeline={timeline}
              gaps={gaps}
              onSelect={(from, to) => changeConditions((old) => withCondition(old, timeCondition(from, to)))}
              onJump={(time) => void jumpTo(time)}
            />
          </Box>
          <Box sx={{ flex: 1, minHeight: 0, display: 'flex', borderTop: 1, borderColor: 'divider', bgcolor: 'background.paper' }}>
            {noMatch ? (
              <Centered>
                <Typography gutterBottom>{texts.noFilterMatch}</Typography>
                <Button variant="outlined" onClick={() => changeConditions(() => [])}>
                  {texts.clearAll}
                </Button>
              </Centered>
            ) : (
              <>
                {status ? (
                  <MessageTable
                    icd={icd}
                    fields={fields}
                    gaps={gaps}
                    search={status.id}
                    matches={matches}
                    columns={columns}
                    selected={selected}
                    jump={jump}
                    onSelect={setSelected}
                    onColumns={setColumns}
                    onMissing={restart}
                  />
                ) : (
                  <Box sx={{ flex: 1 }}>{!failure && <LinearProgress aria-label={texts.loading} />}</Box>
                )}
                {/* It stays while a new search starts, so that the chosen tab and the open rows are kept. */}
            <Box
              component="section"
              aria-label={texts.messageDetails}
              sx={{ width: 420, flexShrink: 0, display: 'flex', flexDirection: 'column', borderLeft: 1, borderColor: 'divider' }}
            >
              {state?.error && <Alert severity="error">{state.error}</Alert>}
              {state?.message && (
                <Details
                  icd={icd}
                  message={state.message}
                  hasPrevious={selected.index > 0}
                  hasNext={selected.index < matches - 1}
                  onReplay={() => onReplay({ recordingId: id, conditions: [], number: state.message!.number }, icd)}
                  onStep={(by) => setSelected((old) => ({ index: old.index + by, number: old.number }))}
                  onFilter={(condition) => changeConditions((old) => withCondition(old, condition))}
                  onColumn={(path) => {
                    if (!columns.includes(path)) setColumns([...columns, path]);
                  }}
                />
              )}
            </Box>
              </>
            )}
          </Box>
        </>
      )}
    </Box>
  );
}
