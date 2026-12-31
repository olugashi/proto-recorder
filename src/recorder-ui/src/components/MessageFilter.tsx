import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Popover from '@mui/material/Popover';
import { useMemo, useState } from 'react';
import type { Icd, IcdMessage, Issue } from '../api/types';
import { describeCondition, joinConditions, simpleComparisons, splitConditions, type Comparison } from '../model/condition';
import { fieldOf, fieldPaths } from '../model/paths';
import { texts } from '../texts';
import { FilterChip } from './FilterChip';
import { FilterInput } from './FilterInput';
import { ValueForm } from './ValueForm';

/** `replaces` is the index of the condition that is changed. */
type Place = { kind: 'form'; comparison: Comparison | null; replaces: number | null } | { kind: 'text' };

interface Props {
  icd: Icd;
  message: IcdMessage;
  text: string;
  issue: Issue | undefined;
  onChange: (text: string) => void;
}

/** The conditions under which a message is recorded, as chips. All of them must be true. */
export function MessageFilter({ icd, message, text, issue, onChange }: Props) {
  const [open, setOpen] = useState<{ place: Place; top: number; left: number } | null>(null);
  const fields = useMemo(() => fieldPaths(icd, [message.typeName]), [icd, message.typeName]);
  const conditions = splitConditions(text);

  const show = (place: Place, anchor: HTMLElement) => {
    const { bottom, left } = anchor.getBoundingClientRect();
    setOpen({ place, top: bottom, left });
  };
  const close = () => setOpen(null);

  const openChip = (index: number, anchor: HTMLElement) => {
    const parts = simpleComparisons(conditions[index]);
    const comparison = parts?.length === 1 && fieldOf(fields, parts[0].name) ? parts[0] : null;
    show(comparison ? { kind: 'form', comparison, replaces: index } : { kind: 'text' }, anchor);
  };

  const put = (condition: string, replaces: number | null) => {
    const next = replaces === null ? [...conditions, condition] : conditions.map((c, i) => (i === replaces ? condition : c));
    onChange(joinConditions([...new Set(next)]));
    close();
  };

  return (
    <>
      {conditions.map((condition, index) => (
        <FilterChip
          key={condition}
          name={describeCondition(condition)}
          wrong={!!issue}
          onOpen={(anchor) => openChip(index, anchor)}
          onRemove={() => onChange(joinConditions(conditions.filter((_, i) => i !== index)))}
        />
      ))}
      <Button
        aria-haspopup="dialog"
        aria-label={texts.addConditionTo(message.name)}
        onClick={(e) => show({ kind: 'form', comparison: null, replaces: null }, e.currentTarget)}
      >
        {conditions.length === 0 ? texts.onlyWhen : texts.andWhen}
      </Button>
      <Popover
        open={open !== null}
        anchorReference="anchorPosition"
        anchorPosition={open ?? undefined}
        onClose={close}
        slotProps={{ paper: { role: 'dialog', 'aria-label': texts.filterLabel(message.name) } }}
      >
        {open?.place.kind === 'form' && (
          <>
            <ValueForm
              subject="field"
              fields={fields}
              parts={[]}
              initial={open.place.comparison}
              onAdd={(condition) => open.place.kind === 'form' && put(condition, open.place.replaces)}
            />
            <Button sx={{ mx: 1, mb: 1 }} onClick={() => setOpen({ ...open, place: { kind: 'text' } })}>
              {texts.writeFilter}
            </Button>
          </>
        )}
        {open?.place.kind === 'text' && (
          <Box
            component="form"
            sx={{ display: 'flex', alignItems: 'flex-start', gap: 1, p: 1.5, width: 560 }}
            onSubmit={(e) => {
              e.preventDefault();
              close();
            }}
          >
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <FilterInput icd={icd} message={message.name} text={text} issue={issue} onChange={onChange} onEnter={close} />
            </Box>
            <Button type="submit" variant="contained">
              {texts.done}
            </Button>
          </Box>
        )}
      </Popover>
    </>
  );
}
