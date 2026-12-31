import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { texts } from '../texts';
import { Centered } from './Centered';

export function NoIcd({ busy, onLoad }: { busy: boolean; onLoad: () => void }) {
  return (
    <Centered>
      <Typography variant="h6" component="h2" gutterBottom>
        {texts.noIcdTitle}
      </Typography>
      <Typography color="text.secondary" sx={{ mb: 2 }}>
        {texts.noIcdHelp}
      </Typography>
      <Button variant="contained" disabled={busy} onClick={onLoad}>
        {texts.load}
      </Button>
    </Centered>
  );
}
