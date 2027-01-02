import Delete from '@mui/icons-material/Delete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { Address, AddressPart } from '../api/types';
import { formatAddress } from '../model/format';
import { texts } from '../texts';
import { AddressDialog } from './AddressDialog';

interface Props {
  addresses: readonly Address[];
  parts: AddressPart[];
  onChange: (addresses: Address[]) => void;
  /** Null if no connection can send, so there is nothing to record. */
  includeReplayed: boolean | null;
  onIncludeReplayed: (include: boolean) => void;
}

export function OtherTraffic({ addresses, parts, onChange, includeReplayed, onIncludeReplayed }: Props) {
  const [adding, setAdding] = useState(false);
  return (
    <Box component="section" aria-label={texts.otherTraffic} sx={{ px: 1, pb: 0.5 }}>
      <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, px: 1, maxHeight: 120, overflow: 'auto' }}>
        {addresses.map((address, i) => {
          const text = formatAddress(address, parts);
          return (
            <Box component="li" key={i} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
              <Typography variant="body2" sx={{ flex: 1, overflowWrap: 'anywhere' }}>
                {text}
              </Typography>
              <IconButton
                aria-label={texts.removeAddress(text)}
                onClick={() => onChange(addresses.filter((_, n) => n !== i))}
              >
                <Delete fontSize="small" />
              </IconButton>
            </Box>
          );
        })}
      </Box>
      <Button disabled={parts.length === 0} onClick={() => setAdding(true)}>
        {texts.addAddress}
      </Button>
      {includeReplayed !== null && (
        <FormControlLabel
          sx={{ ml: 1 }}
          label={texts.includeReplayed}
          control={<Checkbox checked={includeReplayed} onChange={(e) => onIncludeReplayed(e.target.checked)} />}
        />
      )}
      {adding && (
        <AddressDialog
          title={texts.addAddressTitle}
          submit={texts.add}
          parts={parts}
          address={null}
          onCancel={() => setAdding(false)}
          onSubmit={(address) => {
            onChange([...addresses, address]);
            setAdding(false);
          }}
        />
      )}
    </Box>
  );
}
