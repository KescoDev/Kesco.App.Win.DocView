# DocView.Infrastructure

Concrete filesystem, configuration, OS and integration adapters belong here or
in dedicated provider assemblies. This empty .NET 10 boundary references
Application; no ORM, imaging library or production adapter has been chosen.
Domain and Application must never reference this assembly. The future composition
root may use its implementations. Add integration/contract tests with each adapter.
