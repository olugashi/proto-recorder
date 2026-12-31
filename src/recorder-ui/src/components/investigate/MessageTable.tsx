import Close from '@mui/icons-material/Close';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import IconButton from '@mui/material/IconButton';
import { Fragment, useCallback, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import type { GapMark, Icd, Row } from '../../api/types';
import { gapLine, gapsBetween } from '../../model/gap';
import { fieldOf, type FieldInfo } from '../../model/paths';
import { clamp, maxFirstRow } from '../../model/rows';
import { texts } from '../../texts';
import { ColumnsButton, columnName } from './ColumnsButton';
import { Scrollbar } from './Scrollbar';
import { cellSx, rowHeight, TableRow, type MessageInfo } from './TableRow';
import { useRows } from './useRows';

const assumedCapacity = 20;
const columnsButtonWidth = 96;

export interface Selection {
  index: number;
  /** Null until the row is loaded. */
  number: number | null;
}

interface Props {
  icd: Icd;
  fields: FieldInfo[];
  gaps: GapMark[];
  search: string;
  matches: number;
  columns: string[];
  selected: Selection;
  /** A new object shows the row with the index at the top. */
  jump: { index: number } | null;
  onSelect: (selection: Selection) => void;
  onColumns: (columns: string[]) => void;
  onMissing: () => void;
}

/** The number of rows that fit, if there were no gap lines. */
function useCapacity() {
  const element = useRef<HTMLDivElement>(null);
  const [capacity, setCapacity] = useState(assumedCapacity);
  useLayoutEffect(() => {
    if (typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(([entry]) =>
      setCapacity(Math.max(1, Math.floor(entry.contentRect.height / rowHeight))),
    );
    observer.observe(element.current!);
    return () => observer.disconnect();
  }, []);
  return { element, capacity };
}

export function MessageTable(props: Props) {
  const { icd, fields, gaps, search, matches, columns, selected, jump, onSelect, onColumns, onMissing } = props;
  const { element: body, capacity } = useCapacity();
  const [first, setFirst] = useState(0);
  const id = useId();
  const maxFirst = maxFirstRow(matches, capacity);
  const top = clamp(first, 0, maxFirst);

  const requested = useMemo(() => columns.filter((c) => !c.startsWith('#')), [columns]);
  // With the row before the first one, to know if a gap is in between.
  const { rowAt, error } = useRows(search, matches, requested, top - 1, top + capacity + 1, onMissing);

  const indexes = Array.from({ length: Math.max(0, Math.min(capacity + 1, matches - top)) }, (_, i) => top + i);
  const gapsAt = (index: number, row: Row | undefined) => {
    const previous = index > 0 ? rowAt(index - 1) : undefined;
    if (!row || (index > 0 && !previous)) return { before: [], after: [] };
    return {
      before: gapsBetween(gaps, previous?.number ?? null, row.number),
      after: index === matches - 1 ? gapsBetween(gaps, row.number, null) : [],
    };
  };
  const shownGaps = indexes.slice(0, capacity).filter((i) => gapsAt(i, rowAt(i)).before.length > 0).length;

  const scrollBy = useCallback(
    (rows: number) => setFirst((old) => clamp(clamp(old, 0, maxFirst) + rows, 0, maxFirst)),
    [maxFirst],
  );

  useEffect(() => {
    const element = body.current!;
    let rest = 0;
    const onWheel = (event: WheelEvent) => {
      if (event.ctrlKey || Math.abs(event.deltaX) > Math.abs(event.deltaY)) return;
      event.preventDefault();
      rest += event.deltaMode === 0 ? event.deltaY / rowHeight : event.deltaY;
      const rows = Math.trunc(rest);
      rest -= rows;
      if (rows !== 0) scrollBy(rows);
    };
    element.addEventListener('wheel', onWheel, { passive: false });
    return () => element.removeEventListener('wheel', onWheel);
  }, [body, scrollBy]);

  useEffect(() => {
    if (jump) setFirst(jump.index);
  }, [jump]);

  // The selected row is visible after it changed.
  useEffect(() => {
    const room = Math.max(1, capacity - shownGaps);
    if (selected.index < top) setFirst(selected.index);
    else if (selected.index >= top + room) setFirst(selected.index - room + 1);
  }, [selected.index]);

  const selectedNumber = rowAt(selected.index)?.number;
  useEffect(() => {
    if (selectedNumber !== undefined && selectedNumber !== selected.number)
      onSelect({ index: selected.index, number: selectedNumber });
  }, [selectedNumber, selected.index, selected.number, onSelect]);

  const select = useCallback((index: number, number: number) => onSelect({ index, number }), [onSelect]);

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.altKey || event.ctrlKey || event.metaKey || matches === 0) return;
    const targets: Record<string, number> = {
      ArrowUp: selected.index - 1,
      ArrowDown: selected.index + 1,
      PageUp: selected.index - capacity,
      PageDown: selected.index + capacity,
      Home: 0,
      End: matches - 1,
    };
    const target = targets[event.key];
    if (target === undefined) return;
    event.preventDefault();
    const index = clamp(target, 0, matches - 1);
    // Also if the selection stays where it is, for example at the end after scrolling away.
    if (index < top || index >= top + capacity - shownGaps) setFirst(index - (event.key === 'Home' ? 0 : capacity - shownGaps - 1));
    onSelect({ index, number: selected.number });
  };

  const names = [texts.columnTime, texts.columnMessage, texts.columnRoute, ...columns.map(columnName)];
  const template = [
    '120px',
    'minmax(140px, 1.2fr)',
    'minmax(140px, 1fr)',
    ...columns.map(() => 'minmax(110px, 1fr)'),
  ].join(' ');
  const minWidth = 400 + columns.length * 110 + columnsButtonWidth;

  const infos = useMemo(
    () =>
      new Map<string, MessageInfo>(
        icd.messages.map((m) => [m.typeName, { name: m.name, route: texts.route(m.sender, m.receiver) }]),
      ),
    [icd],
  );

  const gapRow = (gap: GapMark, key: string) => (
    <Box
      key={key}
      role="presentation"
      sx={{ px: 1, py: 0.25, fontSize: 12, color: 'warning.main', borderTop: 2, borderBottom: 1, borderColor: 'warning.main' }}
    >
      {gapLine(gap)}
    </Box>
  );

  const selectedShown = indexes.includes(selected.index);
  return (
    <Box sx={{ flex: 1, minWidth: 0, minHeight: 0, display: 'flex', flexDirection: 'column' }}>
      {error && <Alert severity="error">{error}</Alert>}
      <Box sx={{ flex: 1, minHeight: 0, display: 'flex' }}>
        <Box sx={{ flex: 1, minWidth: 0, overflowX: 'auto', overflowY: 'hidden' }}>
          <Box
            role="grid"
            aria-label={texts.messageTable}
            aria-rowcount={matches + 1}
            aria-activedescendant={selectedShown ? `${id}-${selected.index}` : undefined}
            tabIndex={0}
            onKeyDown={(event: KeyboardEvent) => {
              // Keys of the buttons in the header are their own.
              if (event.target === event.currentTarget) onKeyDown(event);
            }}
            sx={{ height: '100%', minWidth, display: 'flex', flexDirection: 'column', fontSize: 13 }}
          >
            <Box
              role="row"
              aria-rowindex={1}
              sx={{ display: 'flex', alignItems: 'center', height: 34, borderBottom: 1, borderColor: 'divider', fontWeight: 600 }}
            >
              <Box sx={{ flex: 1, minWidth: 0, display: 'grid', gridTemplateColumns: template }} role="presentation">
                {names.map((name, i) => {
                  const column = columns[i - 3];
                  const unit = column === undefined ? null : fieldOf(fields, column)?.unit;
                  return (
                    <Box key={column ?? name} role="columnheader" title={name} sx={{ ...cellSx, display: 'flex', alignItems: 'center' }}>
                      <Box component="span" sx={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
                        {unit ? `${name} (${unit})` : name}
                      </Box>
                      {column !== undefined && (
                        <IconButton
                          aria-label={texts.removeColumn(name)}
                          onClick={() => onColumns(columns.filter((c) => c !== column))}
                        >
                          <Close sx={{ fontSize: 14 }} />
                        </IconButton>
                      )}
                    </Box>
                  );
                })}
              </Box>
              <Box role="columnheader" sx={{ width: columnsButtonWidth, flexShrink: 0, textAlign: 'right' }}>
                <ColumnsButton fields={fields} columns={columns} onColumns={onColumns} />
              </Box>
            </Box>
            <Box
              ref={body}
              role="rowgroup"
              sx={{
                flex: 1,
                minHeight: 0,
                overflow: 'hidden',
                display: 'flex',
                flexDirection: 'column',
                // At the end, the last row is complete also with gap lines.
                justifyContent: top > 0 && top === maxFirst ? 'flex-end' : 'flex-start',
              }}
            >
              {indexes.slice(0, top > 0 && top === maxFirst ? capacity : capacity + 1).map((index) => {
                const row = rowAt(index);
                const { before, after } = gapsAt(index, row);
                return (
                  <Fragment key={index}>
                    {before.map((gap, i) => gapRow(gap, `before${i}`))}
                    <TableRow
                      id={`${id}-${index}`}
                      index={index}
                      row={row}
                      columns={columns}
                      template={`${template} ${columnsButtonWidth}px`}
                      info={row?.typeName ? infos.get(row.typeName) : undefined}
                      selected={index === selected.index}
                      onSelect={select}
                    />
                    {after.map((gap, i) => gapRow(gap, `after${i}`))}
                  </Fragment>
                );
              })}
            </Box>
          </Box>
        </Box>
        <Scrollbar total={matches} capacity={capacity} rowHeight={rowHeight} first={top} onScroll={setFirst} />
      </Box>
    </Box>
  );
}
