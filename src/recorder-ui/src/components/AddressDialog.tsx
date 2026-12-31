import type { Address, AddressPart } from '../api/types';
import { FieldsDialog } from './FieldsDialog';

interface Props {
  title: string;
  submit: string;
  parts: AddressPart[];
  address: Address | null;
  onCancel: () => void;
  onSubmit: (address: Address) => void;
}

/** One input for each part that the transport has. */
export function AddressDialog({ title, submit, parts, address, onCancel, onSubmit }: Props) {
  return (
    <FieldsDialog
      title={title}
      submit={submit}
      fields={parts.map((part) => ({ ...part, value: address?.parts[part.name] }))}
      onCancel={onCancel}
      onSubmit={(values) => onSubmit({ parts: values })}
    />
  );
}
