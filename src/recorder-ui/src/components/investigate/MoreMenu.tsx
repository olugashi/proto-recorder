import Check from '@mui/icons-material/Check';
import Delete from '@mui/icons-material/Delete';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import TextField from '@mui/material/TextField';
import { useEffect, useState, type FormEvent, type ReactNode } from 'react';
import { deleteFilter, getFilters, saveFilter } from '../../api/investigate';
import type { SavedFilter } from '../../api/types';
import { damaged, notRecognized } from '../../model/condition';
import { failureText } from '../../model/issues';
import { texts } from '../../texts';

export type MoreChoice = '$sender' | '$receiver' | 'address' | 'property' | 'size' | 'text';

interface Props {
  conditions: string[];
  hasAddress: boolean;
  onChoose: (choice: MoreChoice) => void;
  onToggle: (condition: string) => void;
  onLoad: (conditions: string[]) => void;
}

function Item({ children, ...props }: { children: ReactNode; onClick: () => void; 'aria-pressed'?: boolean }) {
  return (
    <Button
      color="inherit"
      fullWidth
      {...props}
      sx={{ justifyContent: 'space-between', textTransform: 'none', textAlign: 'left', px: 1.5 }}
    >
      {children}
    </Button>
  );
}

export function MoreMenu({ conditions, hasAddress, onChoose, onToggle, onLoad }: Props) {
  const [saved, setSaved] = useState<SavedFilter[]>([]);
  const [name, setName] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const attempt = async (action?: () => Promise<void>) => {
    setError(null);
    try {
      await action?.();
      setSaved(await getFilters());
    } catch (failure) {
      setError(failureText(failure));
    }
  };
  useEffect(() => {
    void attempt();
  }, []);

  const save = (event: FormEvent) => {
    event.preventDefault();
    const trimmed = name?.trim();
    if (!trimmed) return;
    void attempt(async () => {
      await saveFilter({ name: trimmed, conditions });
      setName(null);
    });
  };

  const places: [MoreChoice, string][] = [
    ['$sender', texts.levels.$sender],
    ['$receiver', texts.levels.$receiver],
    ...(hasAddress ? [['address', texts.moreAddress] as [MoreChoice, string]] : []),
    ['property', texts.moreProperty],
    ['size', texts.moreSize],
  ];
  const states: [string, string][] = [
    [notRecognized, texts.notInIcd],
    [damaged, texts.markDamaged],
  ];

  return (
    <Box sx={{ width: 280, py: 0.5 }}>
      {places.map(([choice, label]) => (
        <Item key={choice} onClick={() => onChoose(choice)}>
          {label}
        </Item>
      ))}
      {states.map(([condition, label]) => (
        <Item key={condition} aria-pressed={conditions.includes(condition)} onClick={() => onToggle(condition)}>
          {label}
          {conditions.includes(condition) && <Check fontSize="small" />}
        </Item>
      ))}
      <Divider sx={{ my: 0.5 }} />
      <Item onClick={() => onChoose('text')}>{texts.writeFilter}</Item>
      {conditions.length > 0 &&
        (name === null ? (
          <Item onClick={() => setName('')}>{texts.saveFilters}</Item>
        ) : (
          <Box component="form" onSubmit={save} sx={{ display: 'flex', gap: 1, px: 1.5, py: 0.5 }}>
            <TextField
              autoFocus
              placeholder={texts.filtersName}
              value={name}
              onChange={(e) => setName(e.target.value)}
              slotProps={{ htmlInput: { 'aria-label': texts.filtersName } }}
            />
            <Button type="submit">{texts.save}</Button>
          </Box>
        ))}
      {error && <Alert severity="error">{error}</Alert>}
      {saved.length > 0 && (
        <Box role="group" aria-label={texts.savedFilters}>
          <Divider sx={{ my: 0.5 }}>{texts.savedFilters}</Divider>
          {saved.map((entry) => (
            <Box key={entry.name} sx={{ display: 'flex', alignItems: 'center' }}>
              <Item onClick={() => onLoad(entry.conditions)}>{entry.name}</Item>
              <IconButton
                aria-label={texts.deleteFilters(entry.name)}
                onClick={() => void attempt(() => deleteFilter(entry.name))}
              >
                <Delete fontSize="small" />
              </IconButton>
            </Box>
          ))}
        </Box>
      )}
    </Box>
  );
}
