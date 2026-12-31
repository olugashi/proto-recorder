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
  onChange: (text: string) => void;
  onEnter: () => void;
}

export function FilterInput({ icd, message, text, issue, onChange, onEnter }: Props) {
  const errorId = useId();
  return (
    <>
      <TextField
        fullWidth
        multiline
        autoFocus
        error={!!issue}
        placeholder={texts.filterPlaceholder}
        value={text}
        onChange={(e) => onChange(e.target.value.replace(/\n/g, ' '))}
        onKeyDown={(e) => {
          if (e.key !== 'Enter' || e.nativeEvent.isComposing) return;
          e.preventDefault();
          onEnter();
        }}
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
