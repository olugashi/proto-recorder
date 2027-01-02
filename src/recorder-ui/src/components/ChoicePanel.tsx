import Warning from '@mui/icons-material/Warning';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { AddressPart, Connection, Icd, IcdMessage } from '../api/types';
import { fromPlan, groupState, needsAddress, toggleMessages, toPlan } from '../model/choice';
import { formatAddress } from '../model/format';
import { searchMessages } from '../model/messages';
import { texts } from '../texts';
import { AddressDialog } from './AddressDialog';
import { useLoadAddresses } from './LoadAddresses';
import { MessageFilter } from './MessageFilter';
import { MessageList, type Choosing } from './MessageList';
import { OtherTraffic } from './OtherTraffic';
import { SavedChoices } from './SavedChoices';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd;
  parts: AddressPart[];
  session: RecordSession;
  canSend: boolean;
  /** Null if its transport cannot read addresses from a file. */
  addressesTo: Connection | null;
  onAddresses: () => Promise<void>;
}

export function ChoicePanel({ icd, parts, session, canSend, addressesTo, onAddresses }: Props) {
  const { choice, setChoice, wrongFilters, view } = session;
  const [addressFor, setAddressFor] = useState<IcdMessage | null>(null);
  const addresses = useLoadAddresses(icd, addressesTo ?? undefined, onAddresses);
  const shown = searchMessages(icd.messages, view.search);
  const allChosen = groupState(shown, choice.chosen) === true;

  const choosing: Choosing = {
    state: (messages) => groupState(messages, choice.chosen),
    toggle: (messages) => setChoice((old) => toggleMessages(old, messages)),
    mark: ({ typeName, address }) =>
      address &&
      !choice.addresses[typeName] && (
        <Typography variant="caption" color="text.secondary" component="div" sx={{ overflowWrap: 'anywhere' }}>
          {formatAddress(address, parts)}
        </Typography>
      ),
    beside: (message) => {
      const { typeName, name } = message;
      if (!choice.chosen.has(typeName)) return null;
      const entered = choice.addresses[typeName];
      const missing = needsAddress(choice, message, parts);
      return (
        <Box
          role="group"
          aria-label={name}
          sx={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'flex-end', alignItems: 'center', gap: 0.5, maxWidth: '65%' }}
        >
          {(entered || missing) && (
            <Button
              color={missing ? 'warning' : 'primary'}
              startIcon={missing && <Warning />}
              disabled={parts.length === 0}
              onClick={() => setAddressFor(message)}
              sx={{ textTransform: 'none', textAlign: 'left', overflowWrap: 'anywhere' }}
            >
              {missing ? texts.enterAddress : formatAddress(entered, parts)}
            </Button>
          )}
          <MessageFilter
            icd={icd}
            message={message}
            text={choice.filters[typeName] ?? ''}
            issue={wrongFilters.get(typeName)}
            onChange={(text) => setChoice((old) => ({ ...old, filters: { ...old.filters, [typeName]: text } }))}
          />
        </Box>
      );
    },
  };

  return (
    <>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, px: 1, pt: 2 }}>
        <Typography variant="h6" component="h2" sx={{ flex: 1 }}>
          {texts.chooseMessages}
        </Typography>
        {addressesTo && addresses.button}
        <Button disabled={shown.length === 0} onClick={() => setChoice((old) => toggleMessages(old, shown))}>
          {allChosen ? texts.chooseNone : texts.chooseAll}
        </Button>
        <SavedChoices plan={() => toPlan(icd, choice)} onLoad={(plan) => setChoice(fromPlan(plan, icd))} />
      </Box>
      {addresses.message}
      <MessageList messages={icd.messages} view={view} choosing={choosing} />
      <OtherTraffic
        addresses={choice.other}
        parts={parts}
        onChange={(other) => setChoice((old) => ({ ...old, other }))}
        includeReplayed={canSend ? (choice.includeReplayed ?? false) : null}
        onIncludeReplayed={(includeReplayed) => setChoice((old) => ({ ...old, includeReplayed }))}
      />
      {addressFor && (
        <AddressDialog
          title={texts.addressTitle(addressFor.name)}
          submit={texts.save}
          parts={parts}
          address={choice.addresses[addressFor.typeName] ?? addressFor.address}
          onCancel={() => setAddressFor(null)}
          onSubmit={(address) => {
            setChoice((old) => ({ ...old, addresses: { ...old.addresses, [addressFor.typeName]: address } }));
            setAddressFor(null);
          }}
        />
      )}
    </>
  );
}
