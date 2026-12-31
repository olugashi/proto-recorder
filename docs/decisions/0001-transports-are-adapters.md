# 0001: Transports are adapters that describe themselves

**Status:** Accepted

**Context:** RabbitMQ is the first transport, and others will follow. They have different settings and addresses: an exchange and a routing key, a topic, or a host and a port.

**Decision:** Core defines the ports and treats an address as named parts. Each transport is a project that implements the ports and describes its settings, address parts and capabilities. The UI builds its forms, columns and filters from this description. Transports are compiled into the program, not loaded as plugins.

**Consequences:** A new transport changes no existing code except one registration. The contract tests define what a transport must do. The ICD format has only an exchange and a routing key today, so another transport either maps them, or needs an addition to proto-icd.
