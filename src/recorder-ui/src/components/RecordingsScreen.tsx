import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Paper from '@mui/material/Paper';
import Table from '@mui/material/Table';
import TableBody from '@mui/material/TableBody';
import TableCell from '@mui/material/TableCell';
import TableContainer from '@mui/material/TableContainer';
import TableHead from '@mui/material/TableHead';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { useCallback, useEffect, useRef, useState } from 'react';
import { deleteRecording, getRecordings, importRecording, updateRecording } from '../api/recorder';
import type { RecorderStatus, Recording } from '../api/types';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import { Centered } from './Centered';
import { ConfirmDialog } from './ConfirmDialog';
import { FieldsDialog } from './FieldsDialog';
import { RecordingRow } from './RecordingRow';
import { useFileDrop } from './useFileDrop';

type Action = { kind: 'edit' | 'delete'; recording: Recording };

interface Props {
  status: RecorderStatus | null;
  onRecord: () => void;
  onOpen: (id: string) => void;
}

export function RecordingsScreen({ status, onRecord, onOpen }: Props) {
  const [recordings, setRecordings] = useState<Recording[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [importing, setImporting] = useState(false);
  const [action, setAction] = useState<Action | null>(null);
  const [editError, setEditError] = useState<string | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const current = status && status.state !== 'Stopped' ? status.id : null;

  const read = useCallback(async () => {
    try {
      setRecordings(await getRecordings());
    } catch (failure) {
      setError(failureText(failure));
    }
  }, []);

  // Again when a recording starts or ends.
  useEffect(() => {
    void read();
  }, [read, current]);

  const importFile = async (file: File | undefined) => {
    if (!file || importing) return;
    setImporting(true);
    setError(null);
    try {
      await importRecording(file);
      await read();
    } catch (failure) {
      setError(failureText(failure));
    } finally {
      setImporting(false);
    }
  };
  useFileDrop((file) => void importFile(file));

  const close = () => {
    setAction(null);
    setEditError(null);
  };

  const remove = async (recording: Recording) => {
    close();
    setError(null);
    try {
      await deleteRecording(recording.id);
    } catch (failure) {
      setError(failureText(failure));
    }
    await read();
  };

  const save = async (recording: Recording, name: string, description: string) => {
    try {
      await updateRecording(recording.id, name, description);
      close();
      await read();
    } catch (failure) {
      setEditError(failureText(failure));
    }
  };

  const importButton = (
    <Button variant="outlined" disabled={importing} onClick={() => input.current?.click()}>
      {texts.importFile}
    </Button>
  );

  return (
    <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto', display: 'flex', flexDirection: 'column', p: 2, gap: 1 }}>
      <input
        ref={input}
        type="file"
        hidden
        aria-label={texts.chooseRecording}
        onChange={(e) => {
          void importFile(e.target.files?.[0]);
          e.target.value = '';
        }}
      />
      {error && (
        <Alert severity="error" closeText={texts.close} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      {importing && (
        <Box role="status">
          <Typography variant="body2">{texts.importing}</Typography>
          <LinearProgress aria-label={texts.importing} />
        </Box>
      )}
      {recordings === null ? (
        !error && <LinearProgress aria-label={texts.loading} />
      ) : recordings.length === 0 ? (
        <Centered>
          <Typography gutterBottom>{texts.noRecordings}</Typography>
          <Box sx={{ display: 'flex', gap: 1, justifyContent: 'center' }}>
            <Button variant="contained" onClick={onRecord}>
              {texts.record}
            </Button>
            {importButton}
          </Box>
        </Centered>
      ) : (
        <>
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
            <Typography variant="h6" component="h2" sx={{ flex: 1 }}>
              {texts.recordings}
            </Typography>
            {importButton}
          </Box>
          <TableContainer component={Paper} variant="outlined" sx={{ flexShrink: 0 }}>
            <Table size="small" aria-label={texts.recordings}>
              <TableHead>
                <TableRow>
                  <TableCell>{texts.columnName}</TableCell>
                  <TableCell>{texts.columnStart}</TableCell>
                  <TableCell align="right">{texts.duration}</TableCell>
                  <TableCell align="right">{texts.messagesCount}</TableCell>
                  <TableCell align="right">{texts.size}</TableCell>
                  <TableCell>{texts.columnIcd}</TableCell>
                  <TableCell>{texts.connection}</TableCell>
                  <TableCell>{texts.columnActions}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {recordings.map((recording) => (
                  <RecordingRow
                    key={recording.id}
                    recording={recording}
                    current={recording.id === current}
                    onAction={(kind) => (kind === 'open' ? onOpen(recording.id) : setAction({ kind, recording }))}
                  />
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        </>
      )}
      {action?.kind === 'delete' && (
        <ConfirmDialog
          title={texts.deleteRecordingTitle}
          question={texts.deleteRecordingQuestion(action.recording.name || action.recording.id)}
          confirm={texts.confirmDelete}
          onCancel={close}
          onConfirm={() => void remove(action.recording)}
        />
      )}
      {action?.kind === 'edit' && (
        <FieldsDialog
          title={texts.editTitle}
          submit={texts.save}
          error={editError}
          fields={[
            { name: 'name', label: texts.columnName, required: true, value: action.recording.name },
            { name: 'description', label: texts.description, multiline: true, value: action.recording.description },
          ]}
          onCancel={close}
          onSubmit={({ name, description }) => void save(action.recording, name, description)}
        />
      )}
    </Box>
  );
}
