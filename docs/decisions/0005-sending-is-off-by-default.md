# 0005: Sending is off by default

**Status:** Accepted

**Context:** A replay to the wrong broker can control real equipment. The roadmap of proto-icd already says that tools that send are disabled by default, and connect only to brokers that are marked as test environments.

**Decision:** Each connection has "Allow sending", which is off. One guard on the server checks it for every message that leaves the program. The user confirms each replay. Sent messages have a mark, so that they can be recognized.

**Consequences:** Recording from the real system and replaying to a test system need two connections. The mark is an added property, never a change of the bytes.
