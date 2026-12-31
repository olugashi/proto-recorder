import ChevronRight from '@mui/icons-material/ChevronRight';
import ExpandMore from '@mui/icons-material/ExpandMore';
import Box from '@mui/material/Box';
import { useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import type { TreeRow } from '../model/fields';

interface Props<T extends TreeRow> {
  label: string;
  rows: T[];
  /** Given only for a tree with a selection. */
  selectedId?: string | null;
  /** The focus moved to this row. */
  onActivate?: (row: T) => void;
  onToggle: (row: T, open: boolean) => void;
  children: (row: T) => ReactNode;
}

/** An ARIA tree as a flat list of its visible rows. It is one tab stop, and the arrow keys move in it. */
export function Tree<T extends TreeRow>({ label, rows, selectedId, onActivate, onToggle, children }: Props<T>) {
  const [activeId, setActiveId] = useState<string | null>(null);
  const elements = useRef(new Map<string, HTMLElement>());
  const tabStop = rows.find((r) => r.id === activeId) ?? rows.find((r) => r.id === selectedId) ?? rows[0];

  const focus = (row: T | undefined) => row && elements.current.get(row.id)?.focus();

  const onKeyDown = (event: KeyboardEvent, row: T, index: number) => {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    switch (event.key) {
      case 'ArrowDown':
        focus(rows[index + 1]);
        break;
      case 'ArrowUp':
        focus(rows[index - 1]);
        break;
      case 'Home':
        focus(rows[0]);
        break;
      case 'End':
        focus(rows[rows.length - 1]);
        break;
      case 'ArrowRight':
        if (row.expanded === false) onToggle(row, true);
        else if (row.expanded) focus(rows[index + 1]);
        break;
      case 'ArrowLeft':
        if (row.expanded) onToggle(row, false);
        else focus(rows.find((r) => r.id === row.parentId));
        break;
      case 'Enter':
      case ' ':
        if (row.expanded !== undefined) onToggle(row, !row.expanded);
        break;
      default:
        return;
    }
    event.preventDefault();
  };

  return (
    <Box role="tree" aria-label={label}>
      {rows.map((row, index) => (
        <Box
          key={row.id}
          ref={(element: HTMLElement | null) => {
            if (element) elements.current.set(row.id, element);
            else elements.current.delete(row.id);
          }}
          role="treeitem"
          aria-level={row.level}
          aria-posinset={row.posInSet}
          aria-setsize={row.setSize}
          aria-expanded={row.expanded}
          aria-selected={selectedId === undefined ? undefined : selectedId === row.id}
          tabIndex={row === tabStop ? 0 : -1}
          onFocus={() => {
            setActiveId(row.id);
            onActivate?.(row);
          }}
          onClick={(event) => {
            (event.currentTarget as HTMLElement).focus();
            if (row.expanded !== undefined) onToggle(row, !row.expanded);
          }}
          onKeyDown={(event) => onKeyDown(event, row, index)}
          sx={{
            display: 'flex',
            alignItems: 'flex-start',
            gap: 0.5,
            py: 0.5,
            pr: 1,
            pl: 1 + (row.level - 1) * 2,
            cursor: 'pointer',
            borderRadius: 1,
            '&:hover': { bgcolor: 'action.hover' },
            '&[aria-selected="true"]': { bgcolor: 'action.selected', boxShadow: (t) => `inset 3px 0 ${t.palette.primary.main}` },
          }}
        >
          <Box aria-hidden sx={{ width: 20, flexShrink: 0, color: 'text.secondary', display: 'flex' }}>
            {row.expanded === true && <ExpandMore fontSize="small" />}
            {row.expanded === false && <ChevronRight fontSize="small" />}
          </Box>
          <Box sx={{ minWidth: 0, flex: 1, overflowWrap: 'anywhere' }}>{children(row)}</Box>
        </Box>
      ))}
    </Box>
  );
}
