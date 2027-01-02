# Changelog

This project follows [Semantic Versioning](https://semver.org/).

## Unreleased

- The program can be installed on Windows with one setup file, and runs on Linux without Docker. Both contain everything and need no network.
- It loads an ICD of proto-icd, records its messages from RabbitMQ, searches in recordings and replays them.
- The addresses of the messages can come from the JSON file that the programs of a system share.
