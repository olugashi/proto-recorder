# 0007: Transports are NuGet packages of their own

**Status:** Accepted. Extends [0001](0001-transports-are-adapters.md).

## Context

The owner wants to use the code that receives and sends messages in other systems too.

## Decision

- `MessageTransport.Abstractions` has the interfaces, and `MessageTransport.RabbitMq` implements them. Neither knows the recorder, an ICD or Protocol Buffers. A message is an address, properties and bytes.
- `Recorder.Core` references the interfaces, but never an implementation. An architecture test checks both.
- The packages target .NET 8, so older programs can use them. The recorder uses .NET 10.
- The version starts at 0.1.0. The interfaces may still change until replay works.
- Every build creates the packages. Publishing them to a feed is a separate decision of the owner.

## Consequences

- A change of an interface is a change for other systems. It needs a new version of the package.
- The receiver gets a copy of the traffic through its own temporary queue. The package does not consume an existing queue, and has no request and response. A system that needs this needs a further interface.
