import Box from '@mui/material/Box';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useId } from 'react';
import type { Icd, Issue } from '../api/types';
import { issueText } from '../model/issues';
import { monoFont } from '../theme';
import { texts } from '../texts';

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
  const position = Number(issue?.parameters.position);
  const wrong = /^\s*\S*/.exec(text.slice(position))?.[0] ?? '';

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
      {issue && (
        <Box id={errorId} role="alert" sx={{ color: 'error.main', mt: 0.5 }}>
          <Typography variant="caption" component="div">
            {issueText(issue, icd)}
          </Typography>
          {!Number.isNaN(position) && (
            <Box sx={{ fontFamily: monoFont, fontSize: 12, whiteSpace: 'pre-wrap', color: 'text.primary' }}>
              {text.slice(0, position)}
              <Box component="u" sx={{ color: 'error.main', textDecorationThickness: 2, fontWeight: 700 }}>
                {wrong || '\u00a0\u00a0'}
              </Box>
            </Box>
          )}
        </Box>
      )}
    </>
  );
}
