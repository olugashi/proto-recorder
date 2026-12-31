import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import type { Icd } from '../api/types';
import { texts } from '../texts';
import { Centered } from './Centered';
import { MessageDetails } from './MessageDetails';
import { MessageList } from './MessageList';
import type { ListView } from './useListView';

interface Props {
  icd: Icd | null;
  known: boolean;
  busy: boolean;
  view: ListView;
  selected: string | null;
  onSelect: (typeName: string) => void;
  onLoad: () => void;
}

export function IcdScreen({ icd, known, busy, view, selected, onSelect, onLoad }: Props) {
  if (!icd) {
    if (!known) return null;
    return (
      <Centered>
        <Typography variant="h6" component="h2" gutterBottom>
          {texts.noIcdTitle}
        </Typography>
        <Typography color="text.secondary" sx={{ mb: 2 }}>
          {texts.noIcdHelp}
        </Typography>
        <Button variant="contained" disabled={busy} onClick={onLoad}>
          {texts.load}
        </Button>
      </Centered>
    );
  }

  const message = icd.messages.find((m) => m.typeName === selected);
  return (
    <>
      <Box
        component="aside"
        sx={{
          width: 380,
          flexShrink: 0,
          display: 'flex',
          flexDirection: 'column',
          bgcolor: 'background.paper',
          borderRight: 1,
          borderColor: 'divider',
        }}
      >
        <MessageList messages={icd.messages} view={view} selected={message?.typeName ?? null} onSelect={onSelect} />
      </Box>
      <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto' }}>
        {message ? (
          <MessageDetails icd={icd} message={message} />
        ) : (
          <Typography color="text.secondary" sx={{ p: 3 }}>
            {texts.noSelection}
          </Typography>
        )}
      </Box>
    </>
  );
}
