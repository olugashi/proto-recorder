import Box from '@mui/material/Box';
import MenuItem from '@mui/material/MenuItem';
import MenuList from '@mui/material/MenuList';
import Paper from '@mui/material/Paper';
import TextField from '@mui/material/TextField';
import { useId, useRef, useState, type KeyboardEvent } from 'react';
import { flushSync } from 'react-dom';
import { IssueError } from '../../api/client';
import { checkCondition } from '../../api/investigate';
import type { Icd, Issue } from '../../api/types';
import { failureText } from '../../model/issues';
import { suggest, type Vocabulary } from '../../model/suggest';
import { monoFont } from '../../theme';
import { texts } from '../../texts';
import { FilterIssue } from '../FilterIssue';

interface Props {
  recordingId: string;
  icd: Icd;
  words: Vocabulary;
  initial: string;
  onAdd: (condition: string) => void;
  onClose: () => void;
}

/** A condition as text, with suggestions. It is added with Enter after the server checked it. */
export function ConditionInput({ recordingId, icd, words, initial, onAdd, onClose }: Props) {
  const [text, setText] = useState(initial);
  const [caret, setCaret] = useState(initial.length);
  const [highlight, setHighlight] = useState(0);
  const [hidden, setHidden] = useState(true);
  const [wrong, setWrong] = useState<{ text: string; issue: Issue | null; failure: string | null } | null>(null);
  const input = useRef<HTMLInputElement>(null);
  const listId = useId();
  const errorId = useId();

  const { from, to, items } = suggest(text, caret, words);
  const open = !hidden && items.length > 0;
  const active = Math.min(highlight, items.length - 1);
  // The error belongs to the text that was checked.
  const error = wrong?.text === text ? wrong : null;

  const accept = (item: string) => {
    const at = from + item.length;
    // Before the next key, which would otherwise be written at the old place.
    flushSync(() => {
      setText(text.slice(0, from) + item + text.slice(to));
      setCaret(at);
      setHidden(true);
    });
    input.current?.setSelectionRange(at, at);
  };

  const add = async () => {
    const condition = text.trim();
    if (!condition) return;
    try {
      await checkCondition(recordingId, text);
      onAdd(condition);
    } catch (failure) {
      const issue = failure instanceof IssueError ? failure.issue : null;
      setWrong({ text, issue, failure: issue ? null : failureText(failure) });
    }
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (open && (event.key === 'ArrowDown' || event.key === 'ArrowUp')) {
      const step = event.key === 'ArrowDown' ? 1 : -1;
      setHighlight((active + step + items.length) % items.length);
    } else if (open && (event.key === 'Enter' || (event.key === 'Tab' && !event.shiftKey))) accept(items[active]);
    else if (event.key === 'Enter') void add();
    else if (event.key === 'Escape') {
      if (open) setHidden(true);
      else onClose();
    } else return;
    event.preventDefault();
  };

  return (
    <Box sx={{ position: 'relative' }}>
      <TextField
        fullWidth
        autoFocus
        inputRef={input}
        error={!!error}
        placeholder={texts.textFilterPlaceholder}
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          setCaret(e.target.selectionStart ?? e.target.value.length);
          setHighlight(0);
          setHidden(false);
        }}
        onSelect={() => setCaret(input.current?.selectionStart ?? text.length)}
        onKeyDown={onKeyDown}
        onBlur={() => setHidden(true)}
        slotProps={{
          htmlInput: {
            'aria-label': texts.textFilterLabel,
            role: 'combobox',
            'aria-autocomplete': 'list',
            'aria-expanded': open,
            'aria-controls': open ? listId : undefined,
            'aria-activedescendant': open ? `${listId}-${active}` : undefined,
            'aria-describedby': error ? errorId : undefined,
            spellCheck: false,
            style: { fontFamily: monoFont, fontSize: 13 },
          },
        }}
      />
      {open && (
        <Paper elevation={8} sx={{ position: 'absolute', zIndex: 10, mt: 0.5, minWidth: 260 }}>
          <MenuList id={listId} role="listbox" aria-label={texts.suggestions} dense>
            {items.map((item, i) => (
              <MenuItem
                key={item}
                id={`${listId}-${i}`}
                role="option"
                tabIndex={-1}
                selected={i === active}
                aria-selected={i === active}
                sx={{ fontFamily: monoFont, fontSize: 13 }}
                onMouseDown={(e) => {
                  e.preventDefault();
                  accept(item);
                }}
              >
                {item}
              </MenuItem>
            ))}
          </MenuList>
        </Paper>
      )}
      {error && (
        <Box id={errorId}>
          {error.issue ? (
            <FilterIssue icd={icd} text={error.text} issue={error.issue} />
          ) : (
            <Box role="alert" sx={{ color: 'error.main' }}>
              {error.failure}
            </Box>
          )}
        </Box>
      )}
    </Box>
  );
}
