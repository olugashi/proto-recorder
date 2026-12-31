import Box from '@mui/material/Box';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { Icd } from '../api/types';
import { fieldRows, rangeText, showsOptional, typeText } from '../model/fields';
import { monoFont } from '../theme';
import { texts } from '../texts';
import { Tree } from './Tree';

export function FieldTree({ icd, typeName }: { icd: Icd; typeName: string }) {
  const [open, setOpen] = useState<ReadonlySet<string>>(new Set<string>());
  const rows = fieldRows(icd, typeName, open);

  if (rows.length === 0) return <Typography color="text.secondary">{texts.noFields}</Typography>;

  return (
    <Tree
      label={texts.fields}
      rows={rows}
      onToggle={(row, expand) =>
        setOpen((old) => {
          const next = new Set(old);
          if (expand) next.add(row.id);
          else next.delete(row.id);
          return next;
        })
      }
    >
      {(row) => {
        const { field, value } = row;
        const details = field
          ? [
              typeText(icd, field),
              rangeText(field),
              showsOptional(field) ? texts.optional : '',
              field.oneOf ? texts.oneOf(field.oneOf) : '',
            ].filter(Boolean)
          : [String(value.number)];
        const description = field ? field.description : value.description;
        return (
          <>
            <Box sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 2, alignItems: 'baseline' }}>
              <Typography variant="body2" sx={{ fontFamily: monoFont, fontWeight: 600 }}>
                {field ? field.name : value.name}
              </Typography>
              {details.map((detail, i) => (
                <Typography key={i} variant="body2" color="text.secondary">
                  {detail}
                </Typography>
              ))}
            </Box>
            {description && (
              <Typography variant="caption" component="div">
                {description}
              </Typography>
            )}
          </>
        );
      }}
    </Tree>
  );
}
