import Button from '@mui/material/Button';
import Link from '@mui/material/Link';
import TableCell from '@mui/material/TableCell';
import TableRow from '@mui/material/TableRow';
import Typography from '@mui/material/Typography';
import { recordingFileUrl } from '../api/recorder';
import type { Recording } from '../api/types';
import { formatCount, formatDateTime, formatSeconds, formatSize, secondsBetween } from '../model/format';
import { issueText } from '../model/issues';
import { texts } from '../texts';
import { RecordingMarks } from './RecordingMarks';

interface Props {
  recording: Recording;
  /** It is being recorded. */
  current: boolean;
  onAction: (kind: 'open' | 'edit' | 'delete') => void;
}

/** A damaged recording has only its ID and size. */
export function RecordingRow({ recording: r, current, onAction }: Props) {
  const name = r.damaged ? r.id : r.name;
  const known = (value: string) => (r.damaged ? '' : value);

  return (
    <TableRow>
      <TableCell component="th" scope="row" sx={{ minWidth: 180, overflowWrap: 'anywhere' }}>
        {current || r.damaged ? (
          <Typography variant="body2">{name}</Typography>
        ) : (
          <Link component="button" type="button" variant="body2" sx={{ textAlign: 'left' }} onClick={() => onAction('open')}>
            {name}
          </Link>
        )}
        {r.description && (
          <Typography variant="caption" color="text.secondary" component="div">
            {r.description}
          </Typography>
        )}
        <RecordingMarks recording={r} current={current} />
        {!current && !r.completed && !r.damaged && (
          <Typography variant="caption" component="div">
            {texts.notCompletedHelp}
          </Typography>
        )}
        {r.problem && (
          <Typography variant="caption" component="div" color="error">
            {issueText(r.problem)}
          </Typography>
        )}
      </TableCell>
      <TableCell>{known(formatDateTime(r.started))}</TableCell>
      <TableCell align="right">{known(current ? '' : formatSeconds(secondsBetween(r.started, r.ended)))}</TableCell>
      <TableCell align="right">{known(formatCount(r.messages))}</TableCell>
      <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>
        {formatSize(r.fileSize)}
      </TableCell>
      <TableCell>{known(`${r.icdName} ${r.icdVersion}`)}</TableCell>
      <TableCell>{known(r.connection)}</TableCell>
      <TableCell sx={{ whiteSpace: 'nowrap' }}>
        <Button disabled={current || r.damaged} onClick={() => onAction('open')}>
          {texts.open}
        </Button>
        <Button disabled={current || r.damaged} onClick={() => onAction('edit')}>
          {texts.edit}
        </Button>
        {current || r.damaged ? (
          <Button disabled>{texts.export}</Button>
        ) : (
          <Button component="a" href={recordingFileUrl(r.id)} download>
            {texts.export}
          </Button>
        )}
        <Button color="error" disabled={current} onClick={() => onAction('delete')}>
          {texts.delete}
        </Button>
      </TableCell>
    </TableRow>
  );
}
