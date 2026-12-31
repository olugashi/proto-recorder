import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import { useId } from 'react';
import { texts } from '../texts';

interface Props {
  title: string;
  question: string;
  confirm: string;
  onCancel: () => void;
  onConfirm: () => void;
}

export function ConfirmDialog({ title, question, confirm, onCancel, onConfirm }: Props) {
  const id = useId();
  return (
    <Dialog open onClose={onCancel} aria-labelledby={`${id}t`} aria-describedby={`${id}q`}>
      <DialogTitle id={`${id}t`}>{title}</DialogTitle>
      <DialogContent>
        <DialogContentText id={`${id}q`}>{question}</DialogContentText>
      </DialogContent>
      <DialogActions>
        <Button autoFocus onClick={onCancel}>
          {texts.cancel}
        </Button>
        <Button onClick={onConfirm}>{confirm}</Button>
      </DialogActions>
    </Dialog>
  );
}
