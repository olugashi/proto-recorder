# 0004: Filters run on the server

**Status:** Accepted

**Context:** proto-monitor evaluates filters in the browser, on the latest messages. Here the same filter must work while recording, on a million stored messages and for a replay.

**Decision:** The filter language of proto-monitor is implemented once, in Core. The filter form in the UI creates the same syntax tree. The UI asks the server to check a text.

**Consequences:** All levels give the same result everywhere. Shared examples of filters and results protect the compatibility with proto-monitor. There are two implementations of the language in the family, until proto-monitor uses this one.
