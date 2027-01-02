import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormHelperText from '@mui/material/FormHelperText';
import MenuItem from '@mui/material/MenuItem';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import { useState } from 'react';
import { deleteConnection, saveConnection, testConnection } from '../api/recorder';
import type { Connection, ConnectionInput, Setting, Transport } from '../api/types';
import { editConnection, newConnection, toInput } from '../model/connection';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import { ConfirmDialog } from './ConfirmDialog';

interface Props {
  transports: Transport[];
  /** Null for a new connection. */
  connection: Connection | null;
  /** The list changed. Null selects a new connection. */
  onChanged: (id: string | null) => void;
}

type Result = { ok: boolean; text: string };

export function ConnectionForm({ transports, connection, onChanged }: Props) {
  const [form, setForm] = useState<ConnectionInput>(() =>
    connection ? editConnection(connection, transports) : newConnection(transports[0]),
  );
  const [busy, setBusy] = useState<'test' | 'save' | null>(null);
  const [test, setTest] = useState<Result | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [deleting, setDeleting] = useState(false);
  const transport = transports.find((t) => t.kind === form.kind);
  const id = connection?.id ?? null;

  const change = (next: Partial<ConnectionInput>) => {
    setForm((old) => ({ ...old, ...next }));
    setTest(null);
    setError(null);
  };
  const setSetting = (name: string, value: string) => change({ settings: { ...form.settings, [name]: value } });

  const attempt = async (kind: 'test' | 'save', action: () => Promise<void>, failed: (text: string) => void) => {
    setBusy(kind);
    setTest(null);
    setError(null);
    try {
      await action();
    } catch (failure) {
      failed(failureText(failure));
    } finally {
      setBusy(null);
    }
  };

  const input = (setting: Setting) => {
    const { name, label, type, required } = setting;
    if (type === 'YesNo') {
      return (
        <FormControlLabel
          key={name}
          label={label}
          control={
            <Switch checked={form.settings[name] === 'true'} onChange={(e) => setSetting(name, String(e.target.checked))} />
          }
        />
      );
    }
    if (type === 'Secret') {
      const stored = connection?.storedSecrets.includes(name) ?? false;
      const value = form.secrets[name];
      return (
        <Box key={name} sx={{ display: 'flex', gap: 1, alignItems: 'flex-start' }}>
          <TextField
            fullWidth
            type="password"
            autoComplete="new-password"
            label={label}
            required={required && !stored}
            helperText={value === null ? texts.removedSecret : stored ? texts.storedSecret : undefined}
            value={value ?? ''}
            onChange={(e) => change({ secrets: { ...form.secrets, [name]: e.target.value } })}
          />
          {stored && value !== null && (
            <Button sx={{ flexShrink: 0, mt: 0.5 }} onClick={() => change({ secrets: { ...form.secrets, [name]: null } })}>
              {texts.removeSecret}
            </Button>
          )}
        </Box>
      );
    }
    return (
      <TextField
        key={name}
        label={label}
        required={required}
        value={form.settings[name] ?? ''}
        onChange={(e) => setSetting(name, e.target.value)}
        slotProps={{ htmlInput: { inputMode: type === 'Number' ? 'numeric' : undefined } }}
      />
    );
  };

  return (
    <Box
      component="form"
      noValidate
      sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, pt: 1 }}
      onSubmit={(e) => {
        e.preventDefault();
        void attempt('save', async () => onChanged((await saveConnection(id, toInput(form))).id), setError);
      }}
    >
      <TextField label={texts.connectionName} required value={form.name} onChange={(e) => change({ name: e.target.value })} />
      {transports.length > 1 && (
        <TextField
          select
          label={texts.connectionKind}
          value={form.kind}
          onChange={(e) => {
            const next = newConnection(transports.find((t) => t.kind === e.target.value));
            change({ kind: next.kind, settings: next.settings, secrets: {} });
          }}
        >
          {transports.map((t) => (
            <MenuItem key={t.kind} value={t.kind}>
              {t.name}
            </MenuItem>
          ))}
        </TextField>
      )}
      {transport?.settings.map(input)}
      <div>
        <FormControlLabel
          label={texts.allowSending}
          control={<Switch checked={form.allowSending} onChange={(e) => change({ allowSending: e.target.checked })} />}
        />
        <FormHelperText sx={{ mt: 0 }}>{texts.allowSendingHelp}</FormHelperText>
      </div>
      {form.allowSending && (
        <div>
          <FormControlLabel
            label={texts.markSent}
            control={<Switch checked={form.markSent} onChange={(e) => change({ markSent: e.target.checked })} />}
          />
          <FormHelperText sx={{ mt: 0 }}>{texts.markSentHelp}</FormHelperText>
        </div>
      )}
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        <Button
          variant="outlined"
          disabled={busy !== null}
          sx={{ flexShrink: 0 }}
          onClick={() =>
            void attempt(
              'test',
              async () => {
                await testConnection(id, toInput(form));
                setTest({ ok: true, text: texts.connectionWorks });
              },
              (text) => setTest({ ok: false, text }),
            )
          }
        >
          {busy === 'test' ? texts.testing : texts.testConnection}
        </Button>
        {test && (
          <Alert severity={test.ok ? 'success' : 'error'} role={test.ok ? 'status' : 'alert'} sx={{ py: 0 }}>
            {test.text}
          </Alert>
        )}
      </Box>
      {error && <Alert severity="error">{error}</Alert>}
      <Box sx={{ display: 'flex', gap: 1 }}>
        <Button type="submit" variant="contained" disabled={busy !== null}>
          {texts.save}
        </Button>
        {connection && (
          <Button color="error" disabled={busy !== null} onClick={() => setDeleting(true)}>
            {texts.delete}
          </Button>
        )}
      </Box>
      {deleting && connection && (
        <ConfirmDialog
          title={texts.deleteConnectionTitle}
          question={texts.deleteConnectionQuestion(connection.name)}
          confirm={texts.confirmDelete}
          onCancel={() => setDeleting(false)}
          onConfirm={() => {
            setDeleting(false);
            void attempt(
              'save',
              async () => {
                await deleteConnection(connection.id);
                onChanged(null);
              },
              setError,
            );
          }}
        />
      )}
    </Box>
  );
}
