import Box from '@mui/material/Box';
import { useMemo } from 'react';
import { bytesPerLine, decodeBase64, hexLines } from '../../model/hex';
import { monoFont } from '../../theme';

/** `marked` is the position of an error. */
export function HexView({ body, marked }: { body: string; marked: number | null }) {
  const lines = useMemo(() => hexLines(decodeBase64(body)), [body]);

  const part = (values: string[], line: number, separator: string, width: number) => {
    const at = marked === null ? -1 : marked - line * bytesPerLine;
    if (at < 0 || at >= values.length) return values.join(separator).padEnd(width);
    return (
      <>
        {values.slice(0, at).join(separator) + (at > 0 ? separator : '')}
        <Box component="mark" sx={{ bgcolor: 'error.main', color: 'error.contrastText' }}>
          {values[at]}
        </Box>
        {(at + 1 < values.length ? separator : '') + values.slice(at + 1).join(separator)}
        {''.padEnd(width - values.join(separator).length)}
      </>
    );
  };

  return (
    <Box component="pre" sx={{ m: 0, fontFamily: monoFont, fontSize: 12, lineHeight: 1.6 }}>
      {lines.map(({ offset, hex, text }, line) => (
        <div key={offset}>
          <Box component="span" sx={{ color: 'text.secondary' }}>
            {offset}
          </Box>
          {'  '}
          {part(hex, line, ' ', bytesPerLine * 3 - 1)}
          {'  '}
          {part(text, line, '', bytesPerLine)}
        </div>
      ))}
    </Box>
  );
}
