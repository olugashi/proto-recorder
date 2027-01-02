# Changelog

This project follows [Semantic Versioning](https://semver.org/).

## 0.3.0 - 2027-01-02

The first release. proto-recorder records the Protocol Buffers messages of a system that are defined with [proto-icd](https://github.com/olugashi/proto-icd), and sends them back to investigate what happened.

- The program can be installed on Windows with one setup file, and runs on Linux without Docker. Both contain everything and need no network.
- It loads an ICD of proto-icd, records its messages from RabbitMQ, searches in recordings and replays them.
- The addresses of the messages can come from the JSON file that the programs of a system share.
