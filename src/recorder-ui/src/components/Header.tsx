import DarkMode from '@mui/icons-material/DarkMode';
import FileUpload from '@mui/icons-material/FileUpload';
import LightMode from '@mui/icons-material/LightMode';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import type { Icd } from '../api/types';
import { useColorMode } from '../colorMode';
import { texts } from '../texts';

export function Header({ icd, busy, onLoad }: { icd: Icd | null; busy: boolean; onLoad: () => void }) {
  const { mode, toggle } = useColorMode();
  const toggleText = mode === 'dark' ? texts.lightColors : texts.darkColors;

  return (
    <Box
      component="header"
      sx={{
        display: 'flex',
        alignItems: 'center',
        gap: 2,
        px: 2,
        py: 1,
        bgcolor: 'background.paper',
        borderBottom: 1,
        borderColor: 'divider',
      }}
    >
      <Typography variant="h6" component="h1">
        {texts.title}
      </Typography>
      <Typography color="text.secondary" noWrap sx={{ flex: 1 }}>
        {icd && `${icd.name} ${icd.version}`}
      </Typography>
      <Button variant="contained" startIcon={<FileUpload />} disabled={busy} onClick={onLoad}>
        {texts.load}
      </Button>
      <Tooltip title={toggleText}>
        <IconButton aria-label={toggleText} onClick={toggle}>
          {mode === 'dark' ? <LightMode /> : <DarkMode />}
        </IconButton>
      </Tooltip>
    </Box>
  );
}
