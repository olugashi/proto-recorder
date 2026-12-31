import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Popover from '@mui/material/Popover';
import TextField from '@mui/material/TextField';
import { useState } from 'react';
import type { FieldInfo } from '../../model/paths';
import { texts } from '../../texts';
import { CheckList } from './CheckList';

const special: Record<string, string> = { '#number': texts.columnNumber, '#size': texts.size };

export const columnName = (column: string) => special[column] ?? column;

interface Props {
  fields: FieldInfo[];
  columns: string[];
  onColumns: (columns: string[]) => void;
}

export function ColumnsButton({ fields, columns, onColumns }: Props) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [search, setSearch] = useState('');
  const part = search.trim().toLowerCase();
  const options = [...Object.keys(special), ...fields.map((f) => f.path)].filter((c) =>
    columnName(c).toLowerCase().includes(part),
  );

  return (
    <>
      <Button aria-haspopup="dialog" sx={{ textTransform: 'none' }} onClick={(e) => setAnchor(e.currentTarget)}>
        {texts.columns}
      </Button>
      <Popover
        open={anchor !== null}
        anchorEl={anchor}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
        transformOrigin={{ vertical: 'top', horizontal: 'right' }}
        slotProps={{ paper: { role: 'dialog', 'aria-label': texts.columns, sx: { p: 1, width: 320 } } }}
      >
        <TextField
          autoFocus
          fullWidth
          placeholder={texts.searchColumns}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          slotProps={{ htmlInput: { 'aria-label': texts.searchColumns } }}
        />
        <Box sx={{ maxHeight: 320, overflow: 'auto', mt: 0.5 }}>
          <CheckList
            options={options.map((value) => ({ value, label: columnName(value) }))}
            checked={columns}
            onChange={onColumns}
          />
        </Box>
      </Popover>
    </>
  );
}
