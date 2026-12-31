import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import type { ReactNode } from 'react';
import type { IcdMessage } from '../api/types';
import { messageRows, searchMessages, type MessageRow } from '../model/messages';
import { texts } from '../texts';
import { Tree } from './Tree';
import type { ListView } from './useListView';

/** Turns the list into a list with checkboxes. */
export interface Choosing {
  state: (messages: IcdMessage[]) => boolean | 'mixed';
  toggle: (messages: IcdMessage[]) => void;
  mark?: (message: IcdMessage) => ReactNode;
  /** Controls at the end of the row. */
  beside: (message: IcdMessage) => ReactNode;
}

interface Props {
  messages: IcdMessage[];
  view: ListView;
  selected?: string | null;
  onSelect?: (typeName: string) => void;
  choosing?: Choosing;
}

const nothingCollapsed: ReadonlySet<string> = new Set();

export function MessageList({ messages, view, selected, onSelect, choosing }: Props) {
  const { search, setSearch } = view;
  const found = searchMessages(messages, search);
  // A search shows every match, also in a collapsed group.
  const rows = messageRows(found, search.trim() ? nothingCollapsed : view.collapsed);
  /** A group row stands for its messages that the search shows. */
  const membersOf = (row: MessageRow) =>
    row.message ? [row.message] : found.filter((m) => m.module === row.module);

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
            onActivate={(row) => row.message && onSelect?.(row.message.typeName)}
            onToggle={(row, open) => view.setOpen(row.id, open)}
            checked={choosing && ((row) => choosing.state(membersOf(row)))}
            onCheck={choosing && ((row) => choosing.toggle(membersOf(row)))}
            beside={choosing && ((row) => row.message && choosing.beside(row.message))}
          >
            {(row) =>
              row.message ? (
                <>
                  <Typography variant="body2">{row.message.name}</Typography>
                  <Typography variant="caption" color="text.secondary" component="div">
                    {texts.route(row.message.sender, row.message.receiver)}
                  </Typography>
                  {choosing?.mark?.(row.message)}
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
