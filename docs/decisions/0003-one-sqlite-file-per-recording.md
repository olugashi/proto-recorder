# 0003: One SQLite file per recording

**Status:** Accepted

**Context:** A recording must survive a crash, open quickly with a million messages, be searched, and be moved to another computer.

**Decision:** Each recording is one SQLite file with the messages, the gaps, the ICD catalog and a format version. The time, message, address and size have indexes. The content is stored as the original bytes.

**Consequences:** No database server is needed, and deleting or copying a recording is one file. A filter on the content must decode the messages that pass the other levels, so those levels are applied first. A custom format would write faster, but we would have to build the index and the recovery.
