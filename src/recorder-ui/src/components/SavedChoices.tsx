import ArrowDropDown from '@mui/icons-material/ArrowDropDown';
import Delete from '@mui/icons-material/Delete';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import Popover from '@mui/material/Popover';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import { deletePlan, getPlans, savePlan } from '../api/recorder';
import type { Plan, SavedPlan } from '../api/types';
import { failureText } from '../model/issues';
import { texts } from '../texts';
import { FieldsDialog } from './FieldsDialog';

interface Props {
  disabled: boolean;
  plan: () => Plan;
  onLoad: (plan: Plan) => void;
}

export function SavedChoices({ disabled, plan, onLoad }: Props) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [saved, setSaved] = useState<SavedPlan[] | null>(null);
  const [naming, setNaming] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const attempt = async (action: () => Promise<void>) => {
    setError(null);
    try {
      await action();
    } catch (failure) {
      setError(failureText(failure));
    }
  };
  const read = async () => setSaved(await getPlans());

  const close = () => {
    setAnchor(null);
    setNaming(false);
    setError(null);
  };

  return (
    <>
      <Button
        variant="outlined"
        endIcon={<ArrowDropDown />}
        disabled={disabled}
        aria-haspopup="dialog"
        onClick={(e) => {
          setAnchor(e.currentTarget);
          void attempt(read);
        }}
      >
        {texts.choice}
      </Button>
      <Popover
        open={anchor !== null && !naming}
        anchorEl={anchor}
        onClose={close}
        anchorOrigin={{ vertical: 'bottom', horizontal: 'left' }}
        slotProps={{ paper: { role: 'dialog', 'aria-label': texts.savedChoices, sx: { p: 1, width: 320 } } }}
      >
        <Button fullWidth sx={{ justifyContent: 'flex-start' }} onClick={() => setNaming(true)}>
          {texts.saveChoice}
        </Button>
        <Divider sx={{ my: 0.5 }} />
        {error && <Alert severity="error">{error}</Alert>}
        {saved?.length === 0 && (
          <Typography variant="body2" color="text.secondary" sx={{ px: 1 }}>
            {texts.noSavedChoices}
          </Typography>
        )}
        {saved?.map((entry) => (
          <Box key={entry.name} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
            <Button
              color="inherit"
              sx={{ flex: 1, justifyContent: 'flex-start', textTransform: 'none', textAlign: 'left' }}
              onClick={() => {
                onLoad(entry.plan);
                close();
              }}
            >
              {entry.name}
            </Button>
            <IconButton
              aria-label={texts.deleteChoice(entry.name)}
              onClick={() =>
                void attempt(async () => {
                  await deletePlan(entry.name);
                  await read();
                })
              }
            >
              <Delete fontSize="small" />
            </IconButton>
          </Box>
        ))}
      </Popover>
      {naming && (
        <FieldsDialog
          title={texts.saveChoiceTitle}
          submit={texts.save}
          error={error}
          fields={[{ name: 'name', label: texts.connectionName, required: true }]}
          onCancel={close}
          onSubmit={({ name }) =>
            void attempt(async () => {
              await savePlan({ name, plan: plan() });
              close();
            })
          }
        />
      )}
    </>
  );
}
