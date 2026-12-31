import TextField from '@mui/material/TextField';
import { useId } from 'react';
import type { Icd, Issue } from '../api/types';
import { monoFont } from '../theme';
import { texts } from '../texts';
import { FilterIssue } from './FilterIssue';

interface Props {
  icd: Icd;
  message: string;
  text: string;
  issue: Issue | undefined;
  disabled: boolean;
  onChange: (text: string) => void;
}

export function FilterInput({ icd, message, text, issue, disabled, onChange }: Props) {
  const errorId = useId();
  return (
    <>
      <TextField
        fullWidth
        multiline
        autoFocus={text === ''}
        disabled={disabled}
        error={!!issue}
        placeholder={texts.filterPlaceholder}
        value={text}
        onChange={(e) => onChange(e.target.value.replace(/\n/g, ' '))}
        slotProps={{
          htmlInput: {
            'aria-label': texts.filterLabel(message),
            'aria-describedby': issue ? errorId : undefined,
            spellCheck: false,
            style: { fontFamily: monoFont, fontSize: 12 },
          },
        }}
      />
      {issue && <FilterIssue id={errorId} icd={icd} text={text} issue={issue} />}
    </>
  );
}
