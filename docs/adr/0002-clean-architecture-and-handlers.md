# 0002. Clean Architecture; handlers without a mediator library

Status: Accepted (2026-12-09)

## Context

Each service must follow Clean Architecture and avoid over-engineering. The usual shortcut is a mediator and a mapper library (MediatR, AutoMapper, MassTransit),
but their licence terms have moved to commercial, and a mediator is itself an indirection the specification warns against.

## Decision

- Four projects per service: Domain, Application, Infrastructure, API, with the reference rules in `CompanyERP.Architecture.Tests`.
- **One handler per command or query** implementing `IHandler<TRequest, TResponse>`, injected straight into the controller. Validation (FluentValidation) and logging wrap it as
  decorators, registered by `AddHandlersFromAssembly`. A transaction decorator joins in Stage 2. There is no dispatcher.
- Handlers return `Result<T>`; expected failures are values, exceptions are for bugs and infrastructure faults.
- Handlers depend on a small DbContext interface of EF Core abstractions rather than one repository per entity. A repository appears only where loading an aggregate is non-trivial.
- Mapping is written by hand (or a source generator if it becomes repetitive); no runtime mapper.

## Consequences

A little more wiring than a mediator, but every call path is visible in the code and there is no licence risk. If the team later wants a mediator, the handler interface makes
the swap mechanical. Reconsider only after checking the current licence terms.
