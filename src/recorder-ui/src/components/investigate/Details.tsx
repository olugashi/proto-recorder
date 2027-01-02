import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { Icd, MessageContent } from '../../api/types';
import { formatClock, formatCount } from '../../model/format';
import { decodeBase64, hexText } from '../../model/hex';
import { texts } from '../../texts';
import { HexView } from './HexView';
import { ValueTree, type ValueActions } from './ValueTree';

type TabName = 'fields' | 'properties' | 'bytes';

interface Props extends ValueActions {
  icd: Icd;
  message: MessageContent;
  onStep: (by: number) => void;
  hasPrevious: boolean;
  hasNext: boolean;
  onReplay: () => void;
}

export function Details({ icd, message, onStep, hasPrevious, hasNext, onReplay, onFilter, onColumn }: Props) {
  const { content, error, typeName, number } = message;
  const [chosen, setTab] = useState<TabName | null>(null);
  const tab = chosen ?? (content ? 'fields' : 'bytes');
  const info = icd.messages.find((m) => m.typeName === typeName);
  const shown = decodeBase64(message.body).length;
  const actions = { onFilter, onColumn };

  const group = (title: string, value: object, base: string, noColumns = false) =>
    Object.keys(value).length > 0 && (
      <>
        <Typography variant="subtitle2" component="h3" sx={{ mt: 1 }}>
          {title}
        </Typography>
        <ValueTree
          key={`${number} ${base}`}
          label={title}
          icd={null}
          typeName={null}
          value={value}
          base={base}
          noColumns={noColumns}
          {...actions}
        />
      </>
    );

  return (
    <>
      <Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 1, px: 2, pt: 1 }}>
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography variant="h6" component="h2" noWrap>
            {info?.name ?? typeName ?? message.hint ?? texts.notInIcd}
          </Typography>
          <Typography variant="body2" color="text.secondary">
            {formatClock(message.time)}
          </Typography>
        </Box>
        <Button disabled={!hasPrevious} onClick={() => onStep(-1)}>
          {texts.previous}
        </Button>
        <Button disabled={!hasNext} onClick={() => onStep(1)}>
          {texts.next}
        </Button>
      </Box>
      <Tabs value={tab} onChange={(_, value: TabName) => setTab(value)} aria-label={texts.messageDetails}>
        <Tab value="fields" label={texts.fields} />
        <Tab value="properties" label={texts.properties} />
        <Tab value="bytes" label={texts.bytesTab} />
      </Tabs>
      <Box role="tabpanel" sx={{ flex: 1, overflow: 'auto', px: 1, py: 1 }}>
        {error && (
          <Alert severity="error" sx={{ mb: 1 }}>
            {texts.atByte(texts.decodeErrors[error.code], error.position)}
          </Alert>
        )}
        {!content && !error && tab !== 'properties' && (
          <Typography sx={{ px: 1, mb: 1 }}>{texts.notRecognizedMessage}</Typography>
        )}
        {tab === 'fields' && content && (
          <>
            {Object.keys(content).length === 0 && <Typography sx={{ px: 1 }}>{texts.noFields}</Typography>}
            <ValueTree
              key={number}
              label={texts.fields}
              icd={icd}
              typeName={typeName}
              value={content}
              base=""
              {...actions}
            />
            {message.unknown.map((field, i) => (
              <Box key={i} sx={{ px: 1, mt: 0.5 }}>
                <Typography variant="body2">{texts.unknownField(field.number, field.path)}</Typography>
                <Typography variant="body2" sx={{ fontFamily: 'monospace', overflowWrap: 'anywhere' }}>
                  {hexText(field.bytes)}
                </Typography>
              </Box>
            ))}
          </>
        )}
        {tab === 'properties' && (
          <>
            {group(texts.address, message.address.parts, '$address')}
            {group(texts.properties, message.properties, '$property')}
            <Typography variant="body2" color="text.secondary" sx={{ px: 1, mt: 1 }}>
              {texts.numberAndSize(formatCount(number), formatCount(message.size))}
            </Typography>
            <Button sx={{ mt: 1 }} onClick={onReplay}>
              {texts.replayMessage}
            </Button>
          </>
        )}
        {tab === 'bytes' && (
          <>
            {message.size > shown && (
              <Alert severity="info" sx={{ mb: 1 }}>
                {texts.firstBytes(formatCount(shown), formatCount(message.size))}
              </Alert>
            )}
            {shown === 0 ? (
              <Typography sx={{ px: 1 }}>{texts.noBytes}</Typography>
            ) : (
              <HexView body={message.body} marked={error?.position ?? null} />
            )}
          </>
        )}
      </Box>
    </>
  );
}
