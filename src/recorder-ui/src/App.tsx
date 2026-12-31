import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import Typography from '@mui/material/Typography';
import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { getIcd, putIcd, ServerUnreachable, UnexpectedStatus, type Identity } from './api/client';
import type { Icd } from './api/types';
import { Header } from './components/Header';
import { IdentityDialog, TrustDialog } from './components/LoadDialogs';
import { MessageDetails } from './components/MessageDetails';
import { MessageList } from './components/MessageList';
import { issueText } from './model/issues';
import { needsTrust } from './model/packageFile';
import { texts } from './texts';

interface Failure {
  text: string;
  retry?: () => void;
}

type Question = { kind: 'trust' | 'identity'; file: File };

function failureText(error: unknown): string {
  if (error instanceof ServerUnreachable) return texts.unreachable;
  if (error instanceof UnexpectedStatus) return texts.unexpectedStatus(error.status);
  return String(error);
}

function Centered({ children }: { children: ReactNode }) {
  return (
    <Box sx={{ m: 'auto', p: 3, maxWidth: 560, textAlign: 'center' }}>{children}</Box>
  );
}

export function App() {
  const [icd, setIcd] = useState<Icd | null>(null);
  /** False until the server told whether an ICD is loaded. */
  const [known, setKnown] = useState(false);
  const [busy, setBusy] = useState(true);
  const [failure, setFailure] = useState<Failure | null>(null);
  const [question, setQuestion] = useState<Question | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const input = useRef<HTMLInputElement>(null);

  const read = useCallback(async () => {
    setBusy(true);
    setFailure(null);
    try {
      setIcd(await getIcd());
      setKnown(true);
    } catch (error) {
      setFailure({ text: failureText(error), retry: () => void read() });
    } finally {
      setBusy(false);
    }
  }, []);

  useEffect(() => {
    void read();
  }, [read]);

  const upload = async (file: File, identity?: Identity) => {
    setQuestion(null);
    setBusy(true);
    setFailure(null);
    try {
      const result = await putIcd(file, identity);
      if ('icd' in result) {
        setIcd(result.icd);
        setKnown(true);
        return;
      }
      // The first question to the server can have failed. Now it answers, so ask again what is loaded.
      if (!known) {
        setIcd(await getIcd());
        setKnown(true);
      }
      if (result.issue.code === 'icd-identity-required') {
        setQuestion({ kind: 'identity', file });
      } else {
        setFailure({ text: issueText(result.issue) });
      }
    } catch (error) {
      setFailure({ text: failureText(error), retry: () => void upload(file, identity) });
    } finally {
      setBusy(false);
    }
  };

  const choose = async (file: File | undefined) => {
    if (!file || busy || question) return;
    if (await needsTrust(file)) setQuestion({ kind: 'trust', file });
    else await upload(file);
  };

  // A file can be dropped anywhere on the window. The listeners stay, and call the current function.
  const chooseRef = useRef(choose);
  chooseRef.current = choose;
  useEffect(() => {
    const carriesFiles = (e: DragEvent) => e.dataTransfer?.types.includes('Files') ?? false;
    const over = (e: DragEvent) => {
      if (carriesFiles(e)) e.preventDefault();
    };
    const drop = (e: DragEvent) => {
      if (!carriesFiles(e)) return;
      e.preventDefault();
      void chooseRef.current(e.dataTransfer?.files[0]);
    };
    window.addEventListener('dragover', over);
    window.addEventListener('drop', drop);
    return () => {
      window.removeEventListener('dragover', over);
      window.removeEventListener('drop', drop);
    };
  }, []);

  const openDialog = () => input.current?.click();
  const message = icd?.messages.find((m) => m.typeName === selected);
  const cannotStart = !known && !icd && failure !== null;

  return (
    <Box sx={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
      <Header icd={icd} busy={busy} onLoad={openDialog} />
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
          onClose={() => setFailure(null)}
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
        ) : icd ? (
          <>
            <Box
              component="aside"
              sx={{
                width: 380,
                flexShrink: 0,
                display: 'flex',
                flexDirection: 'column',
                bgcolor: 'background.paper',
                borderRight: 1,
                borderColor: 'divider',
              }}
            >
              <MessageList messages={icd.messages} selected={message?.typeName ?? null} onSelect={setSelected} />
            </Box>
            <Box sx={{ flex: 1, minWidth: 0, overflow: 'auto' }}>
              {message ? (
                <MessageDetails icd={icd} message={message} />
              ) : (
                <Typography color="text.secondary" sx={{ p: 3 }}>
                  {texts.noSelection}
                </Typography>
              )}
            </Box>
          </>
        ) : (
          known && (
            <Centered>
              <Typography variant="h6" component="h2" gutterBottom>
                {texts.noIcdTitle}
              </Typography>
              <Typography color="text.secondary" sx={{ mb: 2 }}>
                {texts.noIcdHelp}
              </Typography>
              <Button variant="contained" disabled={busy} onClick={openDialog}>
                {texts.load}
              </Button>
            </Centered>
          )
        )}
      </Box>
      {question?.kind === 'trust' && (
        <TrustDialog onCancel={() => setQuestion(null)} onConfirm={() => void upload(question.file)} />
      )}
      {question?.kind === 'identity' && (
        <IdentityDialog
          onCancel={() => setQuestion(null)}
          onConfirm={(identity) => void upload(question.file, identity)}
        />
      )}
    </Box>
  );
}
