import Autocomplete from '@mui/material/Autocomplete';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import TextField from '@mui/material/TextField';
import { useState, type FormEvent } from 'react';
import { comparison, joinName, numberPattern, type Comparison, type Operator } from '../../model/condition';
import { fieldOf, type FieldInfo, type ValueKind } from '../../model/paths';
import { partLabel } from '../../model/messages';
import { texts } from '../../texts';

/** What the name of the comparison stands for. */
export type ValueSubject = 'field' | 'address' | 'property' | 'size';

const operators: Record<ValueKind, Operator[]> = {
  number: ['==', '!=', '>', '>=', '<', '<='],
  text: ['==', '!=', '~='],
  enum: ['==', '!='],
  yesNo: ['==', '!='],
};

/** The subject of a comparison that exists, and the name as the form has it. */
export function subjectOf(name: string): { subject: ValueSubject; input: string } {
  if (name === '$size') return { subject: 'size', input: '' };
  const level = /^\$(address|property)\.?/.exec(name);
  if (!level) return { subject: 'field', input: name };
  const input = name.slice(level[0].length).replace(/^\["(.*)"\]$/, '$1');
  return { subject: level[1] as ValueSubject, input };
}

interface Props {
  subject: ValueSubject;
  fields: FieldInfo[];
  /** The names of the address parts. */
  parts: string[];
  initial: Comparison | null;
  onAdd: (condition: string) => void;
}

export function ValueForm({ subject, fields, parts, initial, onAdd }: Props) {
  const [name, setName] = useState(initial ? subjectOf(initial.name).input : subject === 'address' ? (parts[0] ?? '') : '');
  const [operator, setOperator] = useState<Operator>(initial?.operator ?? '==');
  const [value, setValue] = useState(initial?.value ?? '');

  const field = subject === 'field' ? fieldOf(fields, name) : undefined;
  const kind: ValueKind = subject === 'size' ? 'number' : (field?.kind ?? 'text');
  // A property can also be a number.
  const offered = subject === 'property' ? operators.number.concat('~=') : operators[kind];
  const used = offered.includes(operator) ? operator : offered[0];
  const choices = field?.kind === 'yesNo' ? ['true', 'false'] : field?.kind === 'enum' ? field.values : null;

  const fullName = () => {
    if (subject === 'size') return '$size';
    if (subject === 'field') return name;
    // A path of a property can be typed, such as headers.tenant.
    if (subject === 'property' && /^[\w.]+$/.test(name)) return `$property.${name}`;
    return joinName(`$${subject}`, name);
  };

  const condition = (() => {
    const target = fullName();
    if (!target || (!name && subject !== 'size') || (subject === 'field' && !field)) return null;
    if (choices && !choices.includes(value)) return null;
    const numeric = kind === 'number' || (subject === 'property' && /^[<>]/.test(used));
    if (numeric && !numberPattern.test(value)) return null;
    const asNumber = numeric || (subject === 'property' && numberPattern.test(value));
    const typed = field?.kind === 'yesNo' ? value === 'true' : asNumber ? Number(value) : value;
    return comparison(target, used, typed);
  })();

  const add = (event: FormEvent) => {
    event.preventDefault();
    if (condition) onAdd(condition);
  };

  return (
    <Box component="form" onSubmit={add} sx={{ display: 'flex', gap: 1, p: 1.5, alignItems: 'flex-start' }}>
      {subject === 'field' && (
        <Autocomplete
          sx={{ width: 260 }}
          options={fields.map((f) => f.path)}
          value={name || null}
          onChange={(_, next) => {
            setName(next ?? '');
            setValue('');
          }}
          renderInput={(props) => <TextField {...props} autoFocus label={texts.field} />}
        />
      )}
      {subject === 'address' && (
        <TextField select autoFocus label={texts.addressPart} value={name} onChange={(e) => setName(e.target.value)} sx={{ width: 180 }}>
          {parts.map((part) => (
            <MenuItem key={part} value={part}>
              {partLabel(part)}
            </MenuItem>
          ))}
        </TextField>
      )}
      {subject === 'property' && (
        <TextField autoFocus label={texts.propertyInput} value={name} onChange={(e) => setName(e.target.value)} />
      )}
      <TextField select label={texts.operator} value={used} onChange={(e) => setOperator(e.target.value as Operator)} sx={{ width: 150 }}>
        {offered.map((o) => (
          <MenuItem key={o} value={o}>
            {texts.operators[o]}
          </MenuItem>
        ))}
      </TextField>
      {choices ? (
        <TextField select label={texts.value} value={choices.includes(value) ? value : ''} onChange={(e) => setValue(e.target.value)} sx={{ width: 200 }}>
          {choices.map((choice) => (
            <MenuItem key={choice} value={choice}>
              {field?.kind === 'yesNo' ? (choice === 'true' ? texts.yes : texts.no) : choice}
            </MenuItem>
          ))}
        </TextField>
      ) : (
        <TextField
          autoFocus={subject === 'size'}
          label={texts.value}
          value={value}
          onChange={(e) => setValue(e.target.value)}
          sx={{ width: 180 }}
          slotProps={{
            input: field?.unit ? { endAdornment: <InputAdornment position="end">{field.unit}</InputAdornment> } : {},
            htmlInput: { inputMode: kind === 'number' ? 'decimal' : 'text' },
          }}
        />
      )}
      <Button type="submit" variant="contained" disabled={!condition} sx={{ mt: 0.5 }}>
        {texts.add}
      </Button>
    </Box>
  );
}
