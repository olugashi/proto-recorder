# UX guidelines

The user investigates an incident. The user knows the messages, but not Protocol Buffers or the broker.

## Screens

| Screen | Purpose | Requirements |
| --- | --- | --- |
| Record | One list to choose messages with their conditions, one Start button, then live counters | REC-011 to REC-013 |
| Recordings | List of recordings | REC-014 |
| Investigate | Time line, filters, table, details. "Replay…" uses the current filter | REC-020, REC-021, REC-030 |
| Replay | Summary, confirmation, controls and progress | REC-030 to REC-033 |
| Send | Form for one message, saved messages, history | REC-040 to REC-042 |

ICD and connections are in the header, because every screen depends on them.

## Principles

0. **Simple first.** A person who opens the program for the first time completes the main task of a screen without help. Only what this task needs is visible. Everything else is one click away. If two designs work, the one with fewer elements is chosen.
1. **One filter bar.** It looks and works the same on every screen. Each level is a removable chip.
2. **Click to filter.** A value in the table or in the details can become a filter.
3. **Recording and sending never look alike.** Sending always shows the name of the connection.
4. **Say what is missing.** A gap, a lost message or a delay is visible, not only in a log.
5. **Errors where they happen,** with a way to fix them.
6. **The same look as proto-monitor,** in light and dark colours.

## Language and accessibility

- All text is in English, in `src/recorder-ui/src/texts.ts`.
- Everything works with only a keyboard, and the focus is always visible.
- Text contrast is at least 4.5:1. Colour is never the only sign of a state.
