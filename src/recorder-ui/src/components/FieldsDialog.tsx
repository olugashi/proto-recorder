import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import { useId, useState, type FormEvent } from 'react';
import { texts } from '../texts';

export interface DialogField {
  name: string;
  label: string;
  required?: boolean;
  value?: string;
  hint?: string;
  multiline?: boolean;
}

interface Props {
  title: string;
  fields: DialogField[];
  submit: string;
  error?: string | null;
  onCancel: () => void;
  /** The values are trimmed. */
  onSubmit: (values: Record<string, string>) => void;
}

export function FieldsDialog({ title, fields, submit, error, onCancel, onSubmit }: Props) {
  const id = useId();
  const [values, setValues] = useState<Record<string, string>>(() =>
    Object.fromEntries(fields.map((f) => [f.name, f.value ?? ''])),
  );
  const complete = fields.every((f) => !f.required || values[f.name].trim() !== '');

  const send = (event: FormEvent) => {
    event.preventDefault();
    if (complete) onSubmit(Object.fromEntries(Object.entries(values).map(([name, v]) => [name, v.trim()])));
  };

  return (
    <Dialog open onClose={onCancel} aria-labelledby={id} fullWidth maxWidth="xs">
      <form onSubmit={send}>
        <DialogTitle id={id}>{title}</DialogTitle>
        <DialogContent>
          {error && <Alert severity="error">{error}</Alert>}
          {fields.map((field, i) => (
            <TextField
              key={field.name}
              autoFocus={i === 0}
              fullWidth
              margin="dense"
              required={field.required}
              multiline={field.multiline}
              minRows={field.multiline ? 2 : undefined}
              label={field.label}
              helperText={field.hint || undefined}
              value={values[field.name]}
              onChange={(e) => setValues((old) => ({ ...old, [field.name]: e.target.value }))}
            />
          ))}
        </DialogContent>
        <DialogActions>
          <Button onClick={onCancel}>{texts.cancel}</Button>
          <Button type="submit" disabled={!complete}>
            {submit}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
