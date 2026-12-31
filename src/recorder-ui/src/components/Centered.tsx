import Box from '@mui/material/Box';
import type { ReactNode } from 'react';

export function Centered({ children }: { children: ReactNode }) {
  return <Box sx={{ m: 'auto', p: 3, maxWidth: 560, textAlign: 'center' }}>{children}</Box>;
}
