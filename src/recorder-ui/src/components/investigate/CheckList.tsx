import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import FormGroup from '@mui/material/FormGroup';

interface Props {
  options: { value: string; label: string }[];
  checked: string[];
  onChange: (checked: string[]) => void;
}

export function CheckList({ options, checked, onChange }: Props) {
  return (
    <FormGroup sx={{ px: 1 }}>
      {options.map(({ value, label }) => (
        <FormControlLabel
          key={value}
          label={label}
          control={
            <Checkbox
              size="small"
              checked={checked.includes(value)}
              onChange={(e) => onChange(e.target.checked ? [...checked, value] : checked.filter((c) => c !== value))}
            />
          }
        />
      ))}
    </FormGroup>
  );
}
