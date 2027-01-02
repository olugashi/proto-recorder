import Box from '@mui/material/Box';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import type { Icd, IcdMessage } from '../api/types';
import { partLabel } from '../model/messages';
import { texts } from '../texts';
import { FieldTree } from './FieldTree';

export function MessageDetails({ icd, message }: { icd: Icd; message: IcdMessage }) {
  const description = icd.types[message.typeName]?.description;
  const properties = Object.entries(message.address?.parts ?? {});

  return (
    <Box sx={{ p: 2 }}>
      <Typography variant="h6" component="h2">
        {message.name}
      </Typography>
      {description && <Typography sx={{ mb: 1 }}>{description}</Typography>}
      <Box
        component="dl"
        sx={{ display: 'grid', gridTemplateColumns: 'max-content 1fr', columnGap: 3, rowGap: 0.5, my: properties.length > 0 ? 2 : 1 }}
      >
        {properties.map(([name, value]) => (
          <Box key={name} sx={{ display: 'contents' }}>
            <Typography component="dt" variant="body2" color="text.secondary">
              {partLabel(name)}
            </Typography>
            <Typography component="dd" variant="body2" sx={{ m: 0, overflowWrap: 'anywhere' }}>
              {value}
            </Typography>
          </Box>
        ))}
      </Box>
      <Typography variant="subtitle2" component="h3" sx={{ mb: 0.5 }}>
        {texts.fields}
      </Typography>
      <Paper variant="outlined" sx={{ py: 0.5 }}>
        <FieldTree key={message.typeName} icd={icd} typeName={message.typeName} />
      </Paper>
    </Box>
  );
}
