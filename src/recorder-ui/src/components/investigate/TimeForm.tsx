import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import { useState, type FormEvent } from 'react';
import { timeCondition, type TimeBounds } from '../../model/condition';
import { fromLocalInput, toLocalInput } from '../../model/timeline';
import { texts } from '../../texts';

export function TimeForm({ bounds, onApply }: { bounds: TimeBounds; onApply: (condition: string | null) => void }) {
  const [from, setFrom] = useState(toLocalInput(bounds.from ?? ''));
  const [to, setTo] = useState(toLocalInput(bounds.to ?? ''));
  const inputs = [
    { label: texts.timeFromLabel, value: from, set: setFrom },
    { label: texts.timeToLabel, value: to, set: setTo },
  ];

  const apply = (event: FormEvent) => {
    event.preventDefault();
    onApply(timeCondition(fromLocalInput(from), fromLocalInput(to)));
  };

  return (
    <Box component="form" onSubmit={apply} sx={{ display: 'flex', gap: 1, p: 1.5, alignItems: 'center' }}>
      {inputs.map(({ label, value, set }) => (
        <TextField
          key={label}
          type="datetime-local"
          label={label}
          value={value}
          onChange={(e) => set(e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { step: 0.001 } }}
        />
      ))}
      <Button type="submit" variant="contained" disabled={!from && !to}>
        {texts.apply}
      </Button>
    </Box>
  );
}
