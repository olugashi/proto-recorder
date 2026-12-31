import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Typography from '@mui/material/Typography';
import { useRef, useState } from 'react';
import { Centered } from './components/Centered';
import { ConnectionsDialog } from './components/ConnectionsDialog';
import { Header } from './components/Header';
import { IcdScreen } from './components/IcdScreen';
import { InvestigateScreen } from './components/investigate/InvestigateScreen';
import { useInvestigations } from './components/investigate/useInvestigations';
import { IdentityDialog, TrustDialog } from './components/LoadDialogs';
import { RecordingsScreen } from './components/RecordingsScreen';
import { RecordScreen } from './components/RecordScreen';
import { useConnections } from './components/useConnections';
import { useFileDrop } from './components/useFileDrop';
import { useIcd } from './components/useIcd';
import { useListView } from './components/useListView';
import { useRecorder } from './components/useRecorder';
import { useRecordSession } from './components/useRecordSession';
import { useScreen } from './components/useScreen';
import { texts } from './texts';

export function App() {
  const { icd, known, busy, failure, question, choose, upload, closeFailure, closeQuestion } = useIcd();
  const { screen, recordingId, setScreen, openRecording } = useScreen();
  const investigations = useInvestigations();
  const [connectionsOpen, setConnectionsOpen] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const view = useListView();
  const connections = useConnections();
  const recorder = useRecorder();
  const session = useRecordSession(icd);
  const input = useRef<HTMLInputElement>(null);

  // On the screen of the recordings, a dropped file is a recording.
  useFileDrop(screen === 'recordings' || connectionsOpen ? null : (file) => void choose(file));

  const openDialog = () => input.current?.click();
  const cannotStart = screen === 'icd' && !known && !icd && failure !== null;

  return (
    <Box sx={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
      <Header
        icd={icd}
        busy={busy}
        screen={screen}
        status={recorder.status}
        onScreen={setScreen}
        onConnections={() => setConnectionsOpen(true)}
        onLoad={openDialog}
      />
      <Box sx={{ height: 4 }}>{busy && <LinearProgress aria-label={texts.loading} />}</Box>
      <input
        ref={input}
        type="file"
        hidden
        accept=".nupkg,.binpb"
        aria-label={texts.chooseFile}
        onChange={(e) => {
          void choose(e.target.files?.[0]);
          e.target.value = '';
        }}
      />
      {failure && !cannotStart && (
        <Alert
          severity="error"
          onClose={closeFailure}
          closeText={texts.close}
          sx={{ mx: 1, mb: 1, '& .MuiAlert-message': { flex: 1 } }}
        >
          {failure.text}
          {failure.retry && (
            <Button color="inherit" onClick={failure.retry} sx={{ ml: 2, py: 0 }}>
              {texts.tryAgain}
            </Button>
          )}
        </Alert>
      )}
      <Box component="main" sx={{ flex: 1, minHeight: 0, display: 'flex' }}>
        {cannotStart ? (
          <Centered>
            <Typography role="alert" gutterBottom>
              {failure.text}
            </Typography>
            <Button variant="outlined" onClick={failure.retry}>
              {texts.tryAgain}
            </Button>
          </Centered>
        ) : screen === 'record' ? (
          <RecordScreen
            icd={icd}
            connections={connections}
            session={session}
            status={recorder.status}
            unanswered={recorder.unanswered}
            onStatus={recorder.update}
            onOpen={openRecording}
            onConnections={() => setConnectionsOpen(true)}
            known={known}
            busy={busy}
            onLoad={openDialog}
          />
        ) : recordingId !== null ? (
          <InvestigateScreen
            key={recordingId}
            id={recordingId}
            investigation={investigations.of(recordingId)}
            onChange={(change) => investigations.change(recordingId, change)}
            onBack={() => setScreen('recordings')}
          />
        ) : screen === 'recordings' ? (
          <RecordingsScreen status={recorder.status} onRecord={() => setScreen('record')} onOpen={openRecording} />
        ) : (
          <IcdScreen
            icd={icd}
            known={known}
            busy={busy}
            view={view}
            selected={selected}
            onSelect={setSelected}
            onLoad={openDialog}
          />
        )}
      </Box>
      {connectionsOpen && <ConnectionsDialog data={connections} onClose={() => setConnectionsOpen(false)} />}
      {question?.kind === 'trust' && <TrustDialog onCancel={closeQuestion} onConfirm={() => void upload(question.file)} />}
      {question?.kind === 'identity' && (
        <IdentityDialog onCancel={closeQuestion} onConfirm={(identity) => void upload(question.file, identity)} />
      )}
    </Box>
  );
}
