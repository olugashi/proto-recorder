import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import { useState, type FormEvent } from 'react';
import type { Identity } from '../api/client';
import { texts } from '../texts';

export function TrustDialog({ onCancel, onConfirm }: { onCancel: () => void; onConfirm: () => void }) {
  return (
    <Dialog open onClose={onCancel} aria-labelledby="trust-title" aria-describedby="trust-question">
      <DialogTitle id="trust-title">{texts.trustTitle}</DialogTitle>
      <DialogContent>
        <DialogContentText id="trust-question">{texts.trustQuestion}</DialogContentText>
      </DialogContent>
      <DialogActions>
        <Button autoFocus onClick={onCancel}>
          {texts.cancel}
        </Button>
        <Button onClick={onConfirm}>{texts.confirmLoad}</Button>
      </DialogActions>
    </Dialog>
  );
}

export function IdentityDialog(props: { onCancel: () => void; onConfirm: (identity: Identity) => void }) {
  const [name, setName] = useState('');
  const [version, setVersion] = useState('');
  const complete = name.trim() !== '' && version.trim() !== '';

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (complete) props.onConfirm({ name: name.trim(), version: version.trim() });
  };

  return (
    <Dialog open onClose={props.onCancel} aria-labelledby="identity-title" fullWidth maxWidth="xs">
      <form onSubmit={submit}>
        <DialogTitle id="identity-title">{texts.identityTitle}</DialogTitle>
        <DialogContent>
          <TextField
            autoFocus
            required
            fullWidth
            margin="dense"
            label={texts.identityName}
            value={name}
            onChange={(e) => setName(e.target.value)}
          />
          <TextField
            required
            fullWidth
            margin="dense"
            label={texts.identityVersion}
            value={version}
            onChange={(e) => setVersion(e.target.value)}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={props.onCancel}>{texts.cancel}</Button>
          <Button type="submit" disabled={!complete}>
            {texts.confirmLoad}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
