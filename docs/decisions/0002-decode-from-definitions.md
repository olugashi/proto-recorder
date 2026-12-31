# 0002: Decode from definitions, not from generated classes

**Status:** Accepted

**Context:** proto-monitor loads the ICD package and uses its generated classes. A recording must also open later, with an older ICD, on another computer. If the recording contained the package, opening a file from another person would run its code.

**Decision:** Loading an ICD gives a catalog: the Protocol Buffers definitions, and the addresses, units and ranges. A `.nupkg` is loaded once to read them. `baseline.binpb` from proto-icd already contains them, without code. Everything after this step uses only the catalog, and each recording contains a copy of it. `Recorder.Icd` has its own codec that reads and writes messages from the definitions.

**Consequences:** Opening a recording is safe, and the ICD can change without a restart. The codec is our own code, so it is tested against generated classes for every type. Before it is written, the first task checks whether the current `Google.Protobuf` still has no dynamic messages. If it has them, we use them instead.
