import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import type { Icd, Issue } from '../api/types';
import { issueText } from '../model/issues';
import { monoFont } from '../theme';

interface Props {
  id?: string;
  icd: Icd;
  text: string;
  issue: Issue;
}

/** Why a filter is wrong, and the text up to the position with the wrong part underlined. */
export function FilterIssue({ id, icd, text, issue }: Props) {
  const position = Number(issue.parameters.position);
  const wrong = /^\s*\S*/.exec(text.slice(position))?.[0] ?? '';

  return (
    <Box id={id} role="alert" sx={{ color: 'error.main', mt: 0.5 }}>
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
  );
}
