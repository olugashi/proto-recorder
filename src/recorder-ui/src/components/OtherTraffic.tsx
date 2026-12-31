import Delete from '@mui/icons-material/Delete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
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
  disabled: boolean;
  onChange: (addresses: Address[]) => void;
}

export function OtherTraffic({ addresses, parts, disabled, onChange }: Props) {
  const [adding, setAdding] = useState(false);
  return (
    <Box component="section" aria-label={texts.otherTraffic} sx={{ p: 1.5, borderTop: 1, borderColor: 'divider' }}>
      <Typography variant="subtitle2" component="h3">
        {texts.otherTraffic}
      </Typography>
      <Typography variant="caption" color="text.secondary" component="p">
        {texts.otherTrafficHelp}
      </Typography>
      <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, maxHeight: 120, overflow: 'auto' }}>
        {addresses.map((address, i) => {
          const text = formatAddress(address, parts);
          return (
            <Box component="li" key={i} sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
              <Typography variant="body2" sx={{ flex: 1, overflowWrap: 'anywhere' }}>
                {text}
              </Typography>
              <IconButton
                aria-label={texts.removeAddress(text)}
                disabled={disabled}
                onClick={() => onChange(addresses.filter((_, n) => n !== i))}
              >
                <Delete fontSize="small" />
              </IconButton>
            </Box>
          );
        })}
      </Box>
      <Button disabled={disabled || parts.length === 0} onClick={() => setAdding(true)}>
        {texts.addAddress}
      </Button>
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
