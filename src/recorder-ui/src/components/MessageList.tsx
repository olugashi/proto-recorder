import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { IcdMessage } from '../api/types';
import { messageRows, searchMessages } from '../model/messages';
import { texts } from '../texts';
import { Tree } from './Tree';

interface Props {
  messages: IcdMessage[];
  selected: string | null;
  onSelect: (typeName: string) => void;
}

const nothingCollapsed: ReadonlySet<string> = new Set();

export function MessageList({ messages, selected, onSelect }: Props) {
  const [search, setSearch] = useState('');
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(nothingCollapsed);
  const found = searchMessages(messages, search);
  // A search shows every match, also in a collapsed group.
  const rows = messageRows(found, search.trim() ? nothingCollapsed : collapsed);

  return (
    <>
      <Box sx={{ p: 1 }}>
        <TextField
          fullWidth
          placeholder={texts.searchLabel}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Escape') setSearch('');
          }}
          slotProps={{ htmlInput: { 'aria-label': texts.searchLabel } }}
        />
      </Box>
      <Box sx={{ flex: 1, overflow: 'auto', px: 0.5, pb: 1 }}>
        {search.trim() && found.length === 0 ? (
          <Box sx={{ p: 2, textAlign: 'center' }}>
            <Typography role="status" gutterBottom>
              {texts.noMatch}
            </Typography>
            <Button onClick={() => setSearch('')}>{texts.clearSearch}</Button>
          </Box>
        ) : (
          <Tree
            label={texts.messageList}
            rows={rows}
            selectedId={selected}
            onActivate={(row) => row.message && onSelect(row.message.typeName)}
            onToggle={(row, open) =>
              setCollapsed((old) => {
                const next = new Set(old);
                if (open) next.delete(row.id);
                else next.add(row.id);
                return next;
              })
            }
          >
            {(row) =>
              row.message ? (
                <>
                  <Typography variant="body2">{row.message.name}</Typography>
                  <Typography variant="caption" color="text.secondary" component="div">
                    {texts.route(row.message.sender, row.message.receiver)}
                  </Typography>
                </>
              ) : (
                <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 1 }}>
                  <Typography variant="subtitle2">{row.module}</Typography>
                  <Typography variant="body2" color="text.secondary">
                    {row.count}
                  </Typography>
                </Box>
              )
            }
          </Tree>
        )}
      </Box>
    </>
  );
}
