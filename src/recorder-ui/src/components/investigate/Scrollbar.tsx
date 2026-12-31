import Box from '@mui/material/Box';
import { useLayoutEffect, useRef } from 'react';
import { maxFirstRow, rowAtScroll, scrollAtRow, scrollHeight } from '../../model/rows';

interface Props {
  total: number;
  capacity: number;
  rowHeight: number;
  first: number;
  onScroll: (first: number) => void;
}

/** A scrollbar for rows that are not all there. The wheel and the keys do the same for the table. */
export function Scrollbar({ total, capacity, rowHeight, first, onScroll }: Props) {
  const element = useRef<HTMLDivElement>(null);
  /** The position that was set here. Its scroll event must not move the rows. */
  const own = useRef<number | null>(null);
  const maxFirst = maxFirstRow(total, capacity);
  const range = () => (element.current?.scrollHeight ?? 0) - (element.current?.clientHeight ?? 0);

  useLayoutEffect(() => {
    const bar = element.current!;
    const position = scrollAtRow(first, range(), maxFirst);
    // A position that stands for this row already stays, so that dragging is not disturbed.
    if (rowAtScroll(bar.scrollTop, range(), maxFirst) === first) return;
    bar.scrollTop = position;
    own.current = bar.scrollTop;
  });

  return (
    <Box
      ref={element}
      aria-hidden
      tabIndex={-1}
      data-testid="scrollbar"
      onScroll={() => {
        const position = element.current!.scrollTop;
        const ignore = own.current !== null && Math.abs(position - own.current) < 1;
        own.current = null;
        if (!ignore) onScroll(rowAtScroll(position, range(), maxFirst));
      }}
      sx={{ width: 14, flexShrink: 0, overflowY: maxFirst > 0 ? 'scroll' : 'hidden', overflowX: 'hidden' }}
    >
      <div style={{ height: scrollHeight(total, rowHeight), width: 1 }} />
    </Box>
  );
}
