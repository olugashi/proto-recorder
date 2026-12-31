import ArrowDropDown from '@mui/icons-material/ArrowDropDown';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Popover from '@mui/material/Popover';
import Typography from '@mui/material/Typography';
import { useMemo, useState } from 'react';
import type { Icd, SearchStatus } from '../../api/types';
import {
  describeCondition,
  equalsAny,
  isTimeCondition,
  messageCondition,
  originOf,
  timeBounds,
  withCondition,
  type Comparison,
  type TimeBounds,
} from '../../model/condition';
import { formatCount } from '../../model/format';
import { addressParts, receivers, senders, type FieldInfo } from '../../model/paths';
import { vocabulary } from '../../model/suggest';
import { texts } from '../../texts';
import { FilterIssue } from '../FilterIssue';
import { CheckList } from './CheckList';
import { ConditionInput } from './ConditionInput';
import { FilterChip } from '../FilterChip';
import { MessagePicker } from './MessagePicker';
import { MoreMenu } from './MoreMenu';
import { TimeForm } from './TimeForm';
import type { SearchFailure } from './useSearch';
import { subjectOf, ValueForm, type ValueSubject } from '../ValueForm';

/** The place that is open. `replaces` is the index of the condition that is changed there. */
type Place = { replaces: number | null } & (
  | { kind: 'message'; chosen: string[] }
  | { kind: 'time'; bounds: TimeBounds }
  | { kind: '$sender' | '$receiver'; values: string[] }
  | { kind: 'value'; subject: ValueSubject; comparison: Comparison | null }
  | { kind: 'more' }
);

type Position = { top: number; left: number };

const below = (element: HTMLElement): Position => {
  const { bottom, left } = element.getBoundingClientRect();
  return { top: bottom, left };
};

interface Props {
  recordingId: string;
  icd: Icd;
  types: string[];
  fields: FieldInfo[];
  /** The start and end of the recording. */
  range: TimeBounds;
  conditions: string[];
  status: SearchStatus | null;
  failure: SearchFailure | null;
  onChange: (conditions: (old: string[]) => string[]) => void;
}

export function FilterBar(props: Props) {
  const { recordingId, icd, types, fields, range, conditions, status, failure, onChange } = props;
  /** The position is kept, because the chip that opened the place can change or go. */
  const [open, setOpen] = useState<{ place: Place; position: Position } | null>(null);
  const [writing, setWriting] = useState<{ text: string; replaces: number | null } | null>(null);
  const words = useMemo(() => vocabulary(icd, fields), [icd, fields]);
  const parts = useMemo(() => addressParts(icd.messages), [icd]);

  const close = () => setOpen(null);
  const put = (condition: string | null, replaces: number | null) =>
    onChange((old) => withCondition(old, condition, replaces));

  /** A list with checkboxes changes its condition at once, and stays open. */
  const putChoice = (place: Place, position: Position, condition: string | null) => {
    const at = place.replaces;
    const next = withCondition(conditions, condition, at);
    const index = condition === null ? -1 : next.indexOf(condition);
    put(condition, at);
    setOpen({ position, place: { ...place, replaces: index < 0 ? null : index } });
  };

  const openChip = (index: number, anchor: HTMLElement) => {
    const origin = originOf(conditions[index], icd.messages);
    if (origin.kind === 'text') return setWriting({ text: conditions[index], replaces: index });
    const replaces = origin.kind === 'more' ? null : index;
    const place: Place =
      origin.kind === 'value'
        ? { kind: 'value', subject: subjectOf(origin.comparison.name).subject, comparison: origin.comparison, replaces }
        : { ...origin, replaces };
    setOpen({ place, position: below(anchor) });
  };

  const time = () => {
    const index = conditions.findIndex(isTimeCondition);
    return index < 0
      ? { kind: 'time' as const, bounds: range, replaces: null }
      : { kind: 'time' as const, bounds: timeBounds(conditions[index]), replaces: index };
  };
  const buttons: [string, () => Place][] = [
    [texts.filterMessage, () => ({ kind: 'message', chosen: [], replaces: null })],
    [texts.filterTime, time],
    [texts.filterValue, () => ({ kind: 'value', subject: 'field', comparison: null, replaces: null })],
    [texts.filterMore, () => ({ kind: 'more', replaces: null })],
  ];

  const content = ({ place, position }: { place: Place; position: Position }) => {
    switch (place.kind) {
      case 'message': {
        const current = place.replaces === null ? null : originOf(conditions[place.replaces] ?? '', icd.messages);
        const chosen = current?.kind === 'message' ? current.chosen : place.chosen;
        return (
          <MessagePicker
            icd={icd}
            types={types}
            chosen={chosen}
            onChange={(next) => putChoice(place, position, messageCondition(icd.messages, next))}
          />
        );
      }
      case '$sender':
      case '$receiver': {
        const current = place.replaces === null ? null : originOf(conditions[place.replaces] ?? '', icd.messages);
        const checked = current?.kind === place.kind ? current.values : [];
        const values = place.kind === '$sender' ? senders(icd.messages) : receivers(icd.messages);
        return (
          <Box sx={{ py: 1, minWidth: 220 }}>
            <CheckList
              options={values.map((value) => ({ value, label: value }))}
              checked={checked}
              onChange={(next) => putChoice(place, position, equalsAny(place.kind, next))}
            />
          </Box>
        );
      }
      case 'time':
        return (
          <TimeForm
            bounds={place.bounds}
            onApply={(condition) => {
              put(condition, place.replaces);
              close();
            }}
          />
        );
      case 'value':
        return (
          <ValueForm
            subject={place.subject}
            fields={fields}
            parts={parts}
            initial={place.comparison}
            onAdd={(condition) => {
              put(condition, place.replaces);
              close();
            }}
          />
        );
      case 'more':
        return (
          <MoreMenu
            conditions={conditions}
            hasAddress={parts.length > 0}
            onChoose={(choice) => {
              if (choice === 'text') {
                setWriting({ text: '', replaces: null });
                close();
              } else if (choice === '$sender' || choice === '$receiver')
                setOpen({ position, place: { kind: choice, values: [], replaces: null } });
              else setOpen({ position, place: { kind: 'value', subject: choice, comparison: null, replaces: null } });
            }}
            onToggle={(condition) => {
              const index = conditions.indexOf(condition);
              if (index < 0) put(condition, null);
              else put(null, index);
              close();
            }}
            onLoad={(loaded) => {
              onChange(() => loaded);
              close();
            }}
          />
        );
    }
  };

  const running = status !== null && !status.done;
  const wrong = failure?.condition ?? null;

  return (
    <Box sx={{ px: 2, pt: 1, pb: 0.5 }}>
      <Box role="group" aria-label={texts.filters} sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: 1 }}>
        {buttons.map(([label, place]) => (
          <Button
            key={label}
            variant="outlined"
            endIcon={<ArrowDropDown />}
            aria-haspopup="dialog"
            onClick={(e) => setOpen({ place: place(), position: below(e.currentTarget) })}
          >
            {label}
          </Button>
        ))}
        {conditions.map((condition, index) => {
          const name = describeCondition(condition);
          return (
            <FilterChip
              key={condition}
              name={name}
              wrong={index === wrong}
              onOpen={(anchor) => openChip(index, anchor)}
              onRemove={() => {
                put(null, index);
                setWriting(null);
              }}
            />
          );
        })}
        {conditions.length > 0 && (
          <Button
            onClick={() => {
              onChange(() => []);
              setWriting(null);
            }}
          >
            {texts.clearAll}
          </Button>
        )}
        <Box sx={{ flex: 1 }} />
        {status && (
          <Typography variant="body2" role="status" sx={{ fontVariantNumeric: 'tabular-nums' }}>
            {texts.matches(formatCount(status.matches), formatCount(status.total))}
            {running && ` ${texts.soFar}`}
          </Typography>
        )}
      </Box>
      <Box sx={{ height: 4, mt: 0.5 }}>
        {running && (
          <LinearProgress
            variant="determinate"
            value={status.total > 0 ? (status.scanned / status.total) * 100 : 0}
            aria-label={texts.searching}
          />
        )}
      </Box>
      {writing && (
        <ConditionInput
          key={`${writing.replaces} ${writing.text}`}
          recordingId={recordingId}
          icd={icd}
          words={words}
          initial={writing.text}
          onAdd={(condition) => {
            put(condition, writing.replaces);
            setWriting(null);
          }}
          onClose={() => setWriting(null)}
        />
      )}
      {failure &&
        (failure.issue && wrong !== null && conditions[wrong] !== undefined ? (
          <FilterIssue icd={icd} text={conditions[wrong]} issue={failure.issue} />
        ) : (
          <Typography role="alert" color="error" variant="body2">
            {failure.text}
          </Typography>
        ))}
      <Popover
        open={open !== null}
        anchorReference="anchorPosition"
        anchorPosition={open?.position}
        onClose={close}
        slotProps={{ paper: { role: 'dialog', 'aria-label': texts.filters } }}
      >
        {open && content(open)}
      </Popover>
    </Box>
  );
}
