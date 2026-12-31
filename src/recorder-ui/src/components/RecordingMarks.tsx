import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import type { Recording } from '../api/types';
import { texts } from '../texts';

export function RecordingMarks({ recording: r, current }: { recording: Recording; current: boolean }) {
  return (
    <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.5 }}>
      {current && <Chip size="small" color="error" variant="outlined" label={texts.markCurrent} />}
      {!current && !r.completed && !r.damaged && (
        <Chip size="small" color="warning" variant="outlined" label={texts.markNotCompleted} />
      )}
      {r.gaps > 0 && <Chip size="small" color="warning" variant="outlined" label={texts.markGaps(r.gaps)} />}
      {r.damaged && <Chip size="small" color="error" variant="outlined" label={texts.markDamaged} />}
    </Box>
  );
}
