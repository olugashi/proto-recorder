import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { Icd } from '../../api/types';
import { groupState, toggleMessages, emptyChoice } from '../../model/choice';
import { texts } from '../../texts';
import { MessageList } from '../MessageList';
import { useListView } from '../useListView';

interface Props {
  icd: Icd;
  /** The type names that occur. */
  types: string[];
  chosen: string[];
  onChange: (chosen: ReadonlySet<string>) => void;
}

export function MessagePicker({ icd, types, chosen, onChange }: Props) {
  const view = useListView();
  const [all, setAll] = useState(false);
  const occurs = (typeName: string) => types.includes(typeName);
  const others = icd.messages.filter((m) => !occurs(m.typeName));
  // Also a chosen message that does not occur is visible.
  const messages = [
    ...icd.messages.filter((m) => occurs(m.typeName)),
    ...others.filter((m) => all || chosen.includes(m.typeName)),
  ];
  const set = new Set(chosen);

  return (
    <Box sx={{ width: 340, maxHeight: 440, display: 'flex', flexDirection: 'column' }}>
      <MessageList
        messages={messages}
        view={view}
        choosing={{
          state: (members) => groupState(members, set),
          toggle: (members) => onChange(toggleMessages({ ...emptyChoice, chosen: set }, members).chosen),
          mark: (message) =>
            !occurs(message.typeName) && (
              <Typography variant="caption" component="div">
                {texts.notInRecording}
              </Typography>
            ),
          beside: () => null,
        }}
      />
      {!all && others.length > 0 && (
        <Button onClick={() => setAll(true)}>{texts.showAllMessages}</Button>
      )}
    </Box>
  );
}
