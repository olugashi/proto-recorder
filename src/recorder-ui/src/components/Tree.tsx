import ChevronRight from '@mui/icons-material/ChevronRight';
import ExpandMore from '@mui/icons-material/ExpandMore';
import Box from '@mui/material/Box';
import Checkbox from '@mui/material/Checkbox';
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
  /** Given for a tree with checkboxes: Space checks, and also Enter or a click on a row that cannot be opened. */
  checked?: (row: T) => boolean | 'mixed';
  onCheck?: (row: T) => void;
  /** Enter on a row that cannot be opened or checked. */
  onOpen?: (row: T, element: HTMLElement) => void;
  /** Controls that belong to a row. They are next to the row and not in it, so that its keys do not act on them. */
  beside?: (row: T) => ReactNode;
  children: (row: T) => ReactNode;
}

/** An ARIA tree as a flat list of its visible rows. It is one tab stop, and the arrow keys move in it. */
export function Tree<T extends TreeRow>({ label, rows, selectedId, onActivate, onToggle, checked, onCheck, onOpen, beside, children }: Props<T>) {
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
        if (onCheck && (event.key === ' ' || row.expanded === undefined)) onCheck(row);
        else if (row.expanded !== undefined) onToggle(row, !row.expanded);
        else onOpen?.(row, event.currentTarget as HTMLElement);
        break;
      default:
        return;
    }
    event.preventDefault();
  };

  return (
    <Box role="tree" aria-label={label}>
      {rows.map((row, index) => (
        <Box key={row.id} sx={{ display: 'flex', alignItems: 'center' }}>
          <Box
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
          aria-checked={checked?.(row)}
          tabIndex={row === tabStop ? 0 : -1}
          onFocus={() => {
            setActiveId(row.id);
            onActivate?.(row);
          }}
          onClick={(event) => {
            (event.currentTarget as HTMLElement).focus();
            if (row.expanded !== undefined) onToggle(row, !row.expanded);
            else onCheck?.(row);
          }}
          onKeyDown={(event) => onKeyDown(event, row, index)}
          sx={{
            flex: 1,
            minWidth: 0,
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
          {checked && (
            <Checkbox
              size="small"
              sx={{ p: 0 }}
              checked={checked(row) === true}
              indeterminate={checked(row) === 'mixed'}
              tabIndex={-1}
              slotProps={{ input: { 'aria-hidden': true, tabIndex: -1 } }}
              onClick={(event) => {
                event.stopPropagation();
                onCheck?.(row);
              }}
            />
          )}
          <Box sx={{ minWidth: 0, flex: 1, overflowWrap: 'anywhere' }}>{children(row)}</Box>
        </Box>
          {beside?.(row)}
        </Box>
      ))}
    </Box>
  );
}
