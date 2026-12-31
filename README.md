# Continuum

An open-source framework based on .NET, Microsoft Orleans and KurrentDB.

## Packages

All packages are pre-release, so installing them needs the `--prerelease` option:

```shell
dotnet add package Continuum.Domain.Orleans --prerelease
```

### Domain

| Package | Description |
|---|---|
| [Continuum.Domain](src/Domain/README.md) | Host-independent abstractions for event-driven state, sessions, state machines and save-changes responses. |
| [Continuum.Domain.Orleans](src/Domain.Orleans/README.md) | Event-driven grains, transactional sessions and state machines for Orleans. |
| [Continuum.Domain.Orleans.TestHarness](src/Domain.Orleans.TestHarness/README.md) | Given/When/Then test harnesses for event-driven and state machine grains. |

### Event sourcing

| Package | Description |
|---|---|
| [Continuum.EventSourcing.Orleans](src/EventSourcing.Orleans/README.md) | Shared log-consistency support used by the storage providers. |
| [Continuum.EventSourcing.Orleans.KurrentDB](src/EventSourcing.Orleans.KurrentDB/README.md) | Stores each grain's events in its own KurrentDB stream. |
| [Continuum.EventSourcing.Orleans.CosmosDB](src/EventSourcing.Orleans.CosmosDB/README.md) | Stores events as items in an Azure Cosmos DB container. |
| [Continuum.EventSourcing](src/EventSourcing/README.md) | Placeholder for host-independent abstractions. Contains no types yet. |

### Streaming

| Package | Description |
|---|---|
| [Continuum.Streaming](src/Streaming/README.md) | Provider-neutral streamed events, checkpoint stores and subscriptions. |
| [Continuum.Streaming.Orleans](src/Streaming.Orleans/README.md) | Stream subscriber and projection grains with duplicate protection. |
| [Continuum.Streaming.Orleans.KurrentDB.StreamProvider](src/Streaming.Orleans.KurrentDB.StreamProvider/README.md) | KurrentDB stream provider for Orleans, with catch-up and persistent subscriptions. |
| [Continuum.Streaming.Orleans.KurrentDB.SelfHostedSubscriptions](src/Streaming.Orleans.KurrentDB.SelfHostedSubscriptions/README.md) | KurrentDB catch-up subscriptions for worker services. |
| [Continuum.Streaming.Orleans.KurrentDB.Abstractions](src/Streaming.Orleans.KurrentDB.Abstractions/README.md) | Connections, the checkpoint store and other KurrentDB support shared by the two packages above. |
| [Continuum.Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions](src/Streaming.Orleans.Azure.CosmosDB.SelfHostedSubscriptions/README.md) | Azure Cosmos DB change feed subscriptions for worker services. |
| [Continuum.Streaming.Orleans.Azure.Storage](src/Streaming.Orleans.Azure.Storage/README.md) | Azure Table Storage checkpoint store. |
| [Continuum.Streaming.Orleans.TestHarness](src/Streaming.Orleans.TestHarness/README.md) | Given/When/Then test harness for projection grains. |

### Grain state storage

| Package | Description |
|---|---|
| [Continuum.Persistence.Orleans.KurrentDB](src/Persistence.Orleans.KurrentDB/README.md) | KurrentDB grain storage provider for Orleans. |
| [Continuum.Persistence.Orleans](src/Persistence.Orleans/README.md) | Orleans foundation for the grain storage providers. |
| [Continuum.Persistence](src/Persistence/README.md) | Placeholder for shared persistence types. Contains no types yet. |

### Results and validation

| Package | Description |
|---|---|
| [Continuum.CSharpFunctionalExtensions](src/CSharpFunctionalExtensions/README.md) | `Result`, `Maybe`, `ValueObject`, and a composable, localizable validation and error model. |
| [Continuum.CSharpFunctionalExtensions.AspNetCore](src/CSharpFunctionalExtensions.AspNetCore/README.md) | Turns `Result` and `Error` values into typed HTTP responses. |
| [Continuum.CSharpFunctionalExtensions.Orleans](src/CSharpFunctionalExtensions.Orleans/README.md) | Orleans serialization surrogates for `Result`, `Maybe` and the error types. |
| [Continuum.CSharpFunctionalExtensions.Validators.US](src/CSharpFunctionalExtensions.Validators.US/README.md) | United States specific validators (phone number, zip code, state abbreviation, tax ID). |

### Core and utilities

| Package | Description |
|---|---|
| [Continuum.Core](src/Core/README.md) | Type mapping, event metadata, stream name abstractions and GUID providers. |
| [Continuum.Core.Orleans](src/Core.Orleans/README.md) | Orleans building blocks shared by the other packages: event sourcing attributes, the grain storage serializer and tenant keys. |
| [Continuum.Orleans.KurrentDB](src/Orleans.KurrentDB/README.md) | Credential options and the storage exception shared by the KurrentDB providers. |
| [Continuum.NewId](src/NewId/README.md) | Sequential, time-ordered, globally unique identifiers that interoperate with `Guid`. |
| [Continuum.NewId.Orleans](src/NewId.Orleans/README.md) | Microsoft Orleans serialization surrogate for `NewId`. |
| [Continuum.ArrayPools](src/ArrayPools/README.md) | Utilities for `ArrayPool`, including pre-warming its buckets. |
| [Continuum.AsyncExtensions](src/AsyncExtensions/README.md) | Helpers for awaiting tuples of tasks. |

## Sample

[Get-R-Done](samples/GetRDone) is a sample Aspire application built on Continuum.

## Building

```shell
dotnet build Continuum.slnx
dotnet test Continuum.slnx
```

## Versioning

All packages in this repository are versioned in lockstep. The version is defined once in
[`Directory.Build.props`](Directory.Build.props) (`VersionPrefix` and `VersionSuffix`) and can be overridden at pack time:

```shell
dotnet pack Continuum.slnx -c Release -o artifacts /p:Version=1.2.3
```

## Releasing

Pushing a version tag runs [`publish.yml`](.github/workflows/publish.yml), which builds, tests and packs the solution, then
publishes every package to nuget.org:

1. Set the version in `Directory.Build.props` and commit it to `main`.
2. Tag that commit with the same version and push the tag, e.g. `git tag -a v0.1.0-preview.1 -m "Continuum 0.1.0-preview.1"`,
   then `git push origin v0.1.0-preview.1`. The workflow stops if the tag and the version differ.
3. Approve the `nuget` deployment on GitHub, if the environment requires a reviewer.

The workflow uses nuget.org [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing), so there is no
API key to store. It needs a policy on nuget.org for this repository, `publish.yml` and the `nuget` environment, and a
`NUGET_USER` repository variable with the nuget.org profile name. A published version can be unlisted but never replaced.

## License

Licensed under the [Apache License 2.0](LICENSE).

## Acknowledgements

Continuum builds on the work of other open-source projects:

- [CSharpFunctionalExtensions](https://github.com/vkhorikov/CSharpFunctionalExtensions) by Vladimir Khorikov (MIT) - the basis for `Result`, `Maybe`, and `ValueObject`.
- [Eveneum](https://github.com/Eveneum/Eveneum) by Eveneum (MIT) - the basis for the Azure Cosmos DB log-consistency provider's storage design.
- [Eventuous](https://github.com/Eventuous/eventuous) by Eventuous HQ OÜ (Apache 2.0) - the basis for the type mapping design.
- [FluentValidation](https://github.com/FluentValidation/FluentValidation) by the .NET Foundation and contributors (Apache 2.0) - the basis for the validators and their localized messages.
- [NewId](https://github.com/phatboyg/NewId) by Chris Patterson (Apache 2.0) - the basis for `NewId`, the sequential, time-ordered identifier.
- [Orleans.EventStore](https://github.com/hongliyu2002/Orleans.EventStore) by Leo Hong (MIT) - the basis for the KurrentDB (formerly EventStoreDB) log-consistency and grain storage providers.

See [NOTICE](NOTICE) for the full attributions.
