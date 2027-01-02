import Circle from '@mui/icons-material/FiberManualRecord';
import DarkMode from '@mui/icons-material/DarkMode';
import FileUpload from '@mui/icons-material/FileUpload';
import LightMode from '@mui/icons-material/LightMode';
import Send from '@mui/icons-material/Send';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import IconButton from '@mui/material/IconButton';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import type { Icd, RecorderStatus, ReplayStatus } from '../api/types';
import { useColorMode } from '../colorMode';
import { formatDuration } from '../model/format';
import { percent } from '../model/replay';
import { texts } from '../texts';
import { screens, type Screen } from './useScreen';

const tabTexts: Record<Screen, string> = {
  icd: texts.tabIcd,
  record: texts.tabRecord,
  recordings: texts.tabRecordings,
  replay: texts.tabReplay,
};

interface Props {
  icd: Icd | null;
  busy: boolean;
  screen: Screen;
  status: RecorderStatus | null;
  replay: ReplayStatus | null;
  onScreen: (screen: Screen) => void;
  onConnections: () => void;
  onLoad: () => void;
}

export function Header({ icd, busy, screen, status, replay, onScreen, onConnections, onLoad }: Props) {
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
      <Tabs
        value={screen}
        aria-label={texts.screens}
        onChange={(_, value: Screen) => onScreen(value)}
        sx={{ my: -1, '& .MuiTab-root': { minWidth: 0 } }}
      >
        {screens.map((s) => (
          <Tab key={s} value={s} label={tabTexts[s]} />
        ))}
      </Tabs>
      <Typography color="text.secondary" noWrap sx={{ flex: 1, minWidth: 0 }}>
        {icd && `${icd.name} ${icd.version}`}
      </Typography>
      {status && status.state !== 'Stopped' && (
        <Button color="inherit" startIcon={<Circle color="error" />} onClick={() => onScreen('record')}>
          {texts.recordingNow}
          <Box component="span" sx={{ ml: 1, fontVariantNumeric: 'tabular-nums' }}>
            {formatDuration(status.duration)}
          </Box>
        </Button>
      )}
      {replay && replay.state !== 'Ended' && (
        <Button color="inherit" startIcon={<Send color="warning" />} onClick={() => onScreen('replay')}>
          {texts.sendingTo(replay.connection)}
          <Box component="span" sx={{ ml: 1, fontVariantNumeric: 'tabular-nums' }}>
            {replay.state === 'Paused' ? texts.paused : `${percent(replay.sent, replay.planned)}%`}
          </Box>
        </Button>
      )}
      <Button onClick={onConnections}>{texts.connections}</Button>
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
