import Warning from '@mui/icons-material/Warning';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { AddressPart, Icd, IcdMessage } from '../api/types';
import {
  chosenMessages,
  fromPlan,
  groupState,
  needsAddress,
  toggleMessages,
  toPlan,
} from '../model/choice';
import { formatAddress } from '../model/format';
import { texts } from '../texts';
import { AddressDialog } from './AddressDialog';
import { FilterInput } from './FilterInput';
import { MessageList, type Choosing } from './MessageList';
import { OtherTraffic } from './OtherTraffic';
import { SavedChoices } from './SavedChoices';
import type { RecordSession } from './useRecordSession';

interface Props {
  icd: Icd | null;
  parts: AddressPart[];
  session: RecordSession;
  /** True during a recording. */
  locked: boolean;
}

export function ChoicePanel({ icd, parts, session, locked }: Props) {
  const { choice, setChoice, wrongFilters } = session;
  const [addressFor, setAddressFor] = useState<IcdMessage | null>(null);
  const [filterOpen, setFilterOpen] = useState<ReadonlySet<string>>(new Set<string>());

  const choosing: Choosing | undefined = icd
    ? {
        state: (messages) => groupState(messages, choice.chosen),
        toggle: (messages) => {
          if (!locked) setChoice((old) => toggleMessages(old, messages));
        },
        mark: (message) =>
          choice.chosen.has(message.typeName) &&
          needsAddress(choice, message, parts) && (
            <Box sx={{ display: 'flex', alignItems: 'center', gap: 0.5 }}>
              <Warning color="warning" sx={{ fontSize: 14 }} />
              <Typography variant="caption">{texts.needsAddress}</Typography>
            </Box>
          ),
        below: (message) => {
          const { typeName, name } = message;
          if (!choice.chosen.has(typeName)) return null;
          const entered = choice.addresses[typeName];
          const filter = choice.filters[typeName] ?? '';
          const open = filterOpen.has(typeName) || filter !== '';
          return (
            <Box role="group" aria-label={name} sx={{ pl: 9, pr: 1, pb: 0.5 }}>
              {entered && (
                <Typography variant="caption" component="div" sx={{ overflowWrap: 'anywhere' }}>
                  {formatAddress(entered, parts)}
                </Typography>
              )}
              {(entered || needsAddress(choice, message, parts)) && (
                <Button disabled={locked || parts.length === 0} onClick={() => setAddressFor(message)}>
                  {texts.enterAddress}
                </Button>
              )}
              {!open && (
                <Button disabled={locked} onClick={() => setFilterOpen((old) => new Set(old).add(typeName))}>
                  {texts.filter}
                </Button>
              )}
              {open && (
                <FilterInput
                  icd={icd}
                  message={name}
                  text={filter}
                  issue={wrongFilters.get(typeName)}
                  disabled={locked}
                  onChange={(text) => {
                    setFilterOpen((old) => new Set(old).add(typeName));
                    setChoice((old) => ({ ...old, filters: { ...old.filters, [typeName]: text } }));
                  }}
                />
              )}
            </Box>
          );
        },
      }
    : undefined;

  return (
    <Box
      component="aside"
      sx={{
        width: 420,
        flexShrink: 0,
        display: 'flex',
        flexDirection: 'column',
        minHeight: 0,
        bgcolor: 'background.paper',
        borderRight: 1,
        borderColor: 'divider',
      }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, px: 1, pt: 1 }}>
        <SavedChoices
          disabled={locked}
          plan={() => toPlan(icd, choice)}
          onLoad={(plan) => setChoice(fromPlan(plan, icd))}
        />
        <Typography variant="body2" role="status" sx={{ flex: 1, textAlign: 'right' }}>
          {texts.chosenCount(chosenMessages(icd, choice).length, icd?.messages.length ?? 0)}
        </Typography>
        <Button
          disabled={locked || choice.chosen.size === 0}
          onClick={() => setChoice((old) => ({ ...old, chosen: new Set() }))}
        >
          {texts.clear}
        </Button>
      </Box>
      {icd ? (
        <MessageList messages={icd.messages} view={session.view} choosing={choosing} />
      ) : (
        <Typography color="text.secondary" sx={{ flex: 1, p: 2 }}>
          {texts.noIcdTitle}
        </Typography>
      )}
      <OtherTraffic
        addresses={choice.other}
        parts={parts}
        disabled={locked}
        onChange={(other) => setChoice((old) => ({ ...old, other }))}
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
    </Box>
  );
}
