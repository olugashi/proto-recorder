import Add from '@mui/icons-material/Add';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import LinearProgress from '@mui/material/LinearProgress';
import List from '@mui/material/List';
import ListItemButton from '@mui/material/ListItemButton';
import ListItemText from '@mui/material/ListItemText';
import { useEffect, useRef, useState } from 'react';
import { texts } from '../texts';
import { ConnectionForm } from './ConnectionForm';
import type { Connections } from './useConnections';

export function ConnectionsDialog({ data, onClose }: { data: Connections; onClose: () => void }) {
  const { transports, connections, loaded, error, reload } = data;
  /** Undefined until the user chooses. Null is a new connection. */
  const [chosen, setChosen] = useState<string | null | undefined>(undefined);
  /** A new form also after saving or deleting. */
  const [version, setVersion] = useState(0);
  const selected = chosen === null ? null : (connections.find((c) => c.id === chosen) ?? connections[0] ?? null);

  useEffect(() => {
    void reload();
  }, [reload]);

  // Saving and deleting replace the form, and the focus with it.
  const list = useRef<HTMLElement>(null);
  useEffect(() => {
    if (version > 0) list.current?.querySelector<HTMLElement>('[aria-current=true], button')?.focus();
  }, [version]);

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md" aria-labelledby="connections-title">
      <DialogTitle id="connections-title">{texts.connectionsTitle}</DialogTitle>
      <DialogContent>
        {error && (
          <Alert severity="error" sx={{ mb: 1 }}>
            {error}
            <Button color="inherit" onClick={() => void reload()} sx={{ ml: 2, py: 0 }}>
              {texts.tryAgain}
            </Button>
          </Alert>
        )}
        {!loaded ? (
          !error && <LinearProgress aria-label={texts.loading} />
        ) : (
          <Box sx={{ display: 'flex', gap: 3, minHeight: 420 }}>
            <Box ref={list} sx={{ width: 220, flexShrink: 0, borderRight: 1, borderColor: 'divider', pr: 1 }}>
              <List dense aria-label={texts.connectionsTitle}>
                {connections.map((c) => (
                  <ListItemButton
                    key={c.id}
                    selected={c.id === selected?.id}
                    aria-current={c.id === selected?.id}
                    onClick={() => setChosen(c.id)}
                  >
                    <ListItemText primary={c.name} sx={{ overflowWrap: 'anywhere' }} />
                  </ListItemButton>
                ))}
              </List>
              <Button startIcon={<Add />} onClick={() => setChosen(null)}>
                {texts.newConnection}
              </Button>
            </Box>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <ConnectionForm
                key={`${selected?.id ?? ''} ${version}`}
                transports={transports}
                connection={selected}
                onChanged={async (id) => {
                  await reload();
                  setChosen(id ?? undefined);
                  setVersion((v) => v + 1);
                }}
              />
            </Box>
          </Box>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{texts.close}</Button>
      </DialogActions>
    </Dialog>
  );
}
