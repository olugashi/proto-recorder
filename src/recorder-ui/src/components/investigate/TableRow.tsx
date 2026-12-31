import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import { memo } from 'react';
import type { Row } from '../../api/types';
import { valueText } from '../../model/content';
import { formatClock, formatCount, formatSize } from '../../model/format';
import { texts } from '../../texts';

export const rowHeight = 30;

export const cellSx = { px: 1, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' } as const;

export interface MessageInfo {
  name: string;
  route: string;
}

interface Props {
  id: string;
  index: number;
  /** Undefined while it is loaded. */
  row: Row | undefined;
  columns: string[];
  template: string;
  info: MessageInfo | undefined;
  selected: boolean;
  onSelect: (index: number, number: number) => void;
}

function cellText(row: Row, column: string, value: () => unknown): string {
  if (column === '#number') return formatCount(row.number);
  if (column === '#size') return formatSize(row.size);
  return valueText(value());
}

export const TableRow = memo(function TableRow({ id, index, row, columns, template, info, selected, onSelect }: Props) {
  // The server sends the values of the fields only.
  const fields = columns.filter((c) => !c.startsWith('#'));
  const name = row && (info?.name ?? row.typeName ?? row.hint ?? texts.notInIcd);

  return (
    <Box
      role="row"
      id={id}
      aria-rowindex={index + 2}
      aria-selected={selected}
      onClick={row && (() => onSelect(index, row.number))}
      sx={{
        display: 'grid',
        gridTemplateColumns: template,
        alignItems: 'center',
        height: rowHeight,
        flexShrink: 0,
        cursor: 'pointer',
        borderBottom: 1,
        borderColor: 'divider',
        fontVariantNumeric: 'tabular-nums',
        '&:hover': { bgcolor: 'action.hover' },
        '&[aria-selected="true"]': {
          bgcolor: 'action.selected',
          boxShadow: (t) => `inset 3px 0 ${t.palette.primary.main}`,
        },
      }}
    >
      {!row ? (
        <Box role="gridcell" sx={{ ...cellSx, color: 'text.secondary' }}>
          {texts.loadingRow}
        </Box>
      ) : (
        <>
          <Box role="gridcell" sx={cellSx}>
            {formatClock(row.time)}
          </Box>
          <Box role="gridcell" sx={{ ...cellSx, display: 'flex', alignItems: 'center', gap: 1 }}>
            <Box component="span" sx={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
              {name}
            </Box>
            {row.damaged && <Chip size="small" color="error" variant="outlined" label={texts.markDamaged} />}
          </Box>
          <Box role="gridcell" sx={cellSx}>
            {info?.route}
          </Box>
          {columns.map((column) => (
            <Box role="gridcell" key={column} sx={cellSx}>
              {cellText(row, column, () => row.values[fields.indexOf(column)])}
            </Box>
          ))}
        </>
      )}
    </Box>
  );
});
