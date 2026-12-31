import Close from '@mui/icons-material/Close';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import { texts } from '../../texts';

interface Props {
  name: string;
  wrong: boolean;
  onOpen: (anchor: HTMLElement) => void;
  onRemove: () => void;
}

/** Two buttons side by side, so that each can be reached and named. */
export function FilterChip({ name, wrong, onOpen, onRemove }: Props) {
  const color = wrong ? 'error' : 'primary';
  return (
    <Box sx={{ display: 'inline-flex', alignItems: 'center', border: 1, borderColor: `${color}.main`, borderRadius: 4 }}>
      <Button
        color={color}
        title={name}
        onClick={(e) => onOpen(e.currentTarget)}
        sx={{ textTransform: 'none', borderRadius: 4, py: 0.25, pl: 1.5, pr: 0.5, minWidth: 0 }}
      >
        <Box component="span" sx={{ maxWidth: 380, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
          {name}
        </Box>
      </Button>
      <IconButton color={color} aria-label={texts.removeFilter(name)} onClick={onRemove} sx={{ p: 0.25, mr: 0.25 }}>
        <Close sx={{ fontSize: 16 }} />
      </IconButton>
    </Box>
  );
}
