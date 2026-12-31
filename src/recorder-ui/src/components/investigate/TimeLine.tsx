import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { useState, type PointerEvent } from 'react';
import type { GapMark, Timeline } from '../../api/types';
import { formatClock, formatCount } from '../../model/format';
import { gapLine } from '../../model/gap';
import { partOfRange, timeAt } from '../../model/timeline';
import { texts } from '../../texts';

const height = 56;
const tickHeight = 18;
/** Where the time is written below the line, as parts of its length. */
const ticks = [0, 0.25, 0.5, 0.75, 1];
/** A shorter drag is a click. */
const clickPixels = 4;

interface Props {
  timeline: Timeline | null;
  gaps: GapMark[];
  onSelect: (from: string, to: string) => void;
  onJump: (time: string) => void;
}

const sum = (values: number[]) => values.reduce((a, b) => a + b, 0);

export function TimeLine({ timeline, gaps, onSelect, onJump }: Props) {
  const [drag, setDrag] = useState<{ start: number; end: number } | null>(null);
  if (!timeline) return <Box sx={{ height: height + tickHeight }} />;
  const { from, to, all, matches } = timeline;
  const max = Math.max(1, ...all);

  const partAt = (event: PointerEvent) => {
    const { left, width } = event.currentTarget.getBoundingClientRect();
    return Math.min(Math.max((event.clientX - left) / (width || 1), 0), 1);
  };

  const finish = (event: PointerEvent) => {
    if (!drag) return;
    setDrag(null);
    const end = partAt(event);
    const { width } = event.currentTarget.getBoundingClientRect();
    if (Math.abs(end - drag.start) * width < clickPixels) onJump(timeAt(from, to, end));
    else onSelect(timeAt(from, to, Math.min(drag.start, end)), timeAt(from, to, Math.max(drag.start, end)));
  };

  const label = [
    texts.timeLine(formatClock(from), formatClock(to), formatCount(sum(all)), formatCount(sum(matches))),
    ...gaps.map(gapLine),
  ].join(' ');

  const bars = (values: number[]) =>
    values.map((count, i) => {
      const size = count === 0 ? 0 : Math.max(2, (count / max) * (height - 4));
      return <rect key={i} x={i + 0.1} width={0.8} y={height - size} height={size} />;
    });

  return (
    <Box>
      <Box
        component="svg"
        role="img"
        aria-label={label}
        viewBox={`0 0 ${all.length} ${height}`}
        preserveAspectRatio="none"
        onPointerDown={(event: PointerEvent) => {
          if (event.button !== 0) return;
          event.preventDefault();
          (event.currentTarget as Element).setPointerCapture?.(event.pointerId);
          const start = partAt(event);
          setDrag({ start, end: start });
        }}
        onPointerMove={(event: PointerEvent) => {
          if (!drag) return;
          const end = partAt(event);
          setDrag({ start: drag.start, end });
        }}
        onPointerUp={finish}
        onPointerCancel={() => setDrag(null)}
        sx={{ display: 'block', width: '100%', height, cursor: 'crosshair', touchAction: 'none', userSelect: 'none' }}
      >
        <title>{texts.timeLineHelp}</title>
        <Box component="g" sx={{ fill: (t) => t.palette.primary.main, opacity: 0.3 }}>
          {bars(all)}
        </Box>
        <Box component="g" sx={{ fill: (t) => t.palette.primary.main }}>
          {bars(matches)}
        </Box>
        {gaps.map((gap, i) => {
          const x = partOfRange(from, to, gap.from) * all.length;
          const width = Math.max(0.8, partOfRange(from, to, gap.time) * all.length - x);
          return (
            <Box component="g" key={i} sx={{ fill: (t) => t.palette.warning.main }}>
              <title>{gapLine(gap)}</title>
              <rect x={x} width={width} y={0} height={height} opacity={0.25} />
              <rect x={x} width={width} y={0} height={6} />
            </Box>
          );
        })}
        {drag && (
          <Box
            component="rect"
            x={Math.min(drag.start, drag.end) * all.length}
            width={Math.abs(drag.end - drag.start) * all.length}
            y={0}
            height={height}
            sx={{ fill: (t) => t.palette.text.primary, opacity: 0.15 }}
          />
        )}
      </Box>
      <Box aria-hidden sx={{ display: 'flex', justifyContent: 'space-between', height: tickHeight }}>
        {ticks.map((part) => (
          <Typography key={part} variant="caption" color="text.secondary" sx={{ lineHeight: `${tickHeight}px` }}>
            {formatClock(timeAt(from, to, part)).split('.')[0]}
          </Typography>
        ))}
      </Box>
    </Box>
  );
}
