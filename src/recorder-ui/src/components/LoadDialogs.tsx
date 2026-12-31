import type { Identity } from '../api/client';
import { texts } from '../texts';
import { ConfirmDialog } from './ConfirmDialog';
import { FieldsDialog } from './FieldsDialog';

export function TrustDialog({ onCancel, onConfirm }: { onCancel: () => void; onConfirm: () => void }) {
  return (
    <ConfirmDialog
      title={texts.trustTitle}
      question={texts.trustQuestion}
      confirm={texts.confirmLoad}
      onCancel={onCancel}
      onConfirm={onConfirm}
    />
  );
}

export function IdentityDialog(props: { onCancel: () => void; onConfirm: (identity: Identity) => void }) {
  return (
    <FieldsDialog
      title={texts.identityTitle}
      fields={[
        { name: 'name', label: texts.identityName, required: true },
        { name: 'version', label: texts.identityVersion, required: true },
      ]}
      submit={texts.confirmLoad}
      onCancel={props.onCancel}
      onSubmit={({ name, version }) => props.onConfirm({ name, version })}
    />
  );
}
