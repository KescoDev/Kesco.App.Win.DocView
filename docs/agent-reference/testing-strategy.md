<!-- Detailed instructions extracted from AGENTS.md. Read only for the current task. Current root AGENTS.md and latest user decisions override historical wording below. Repository paths in code spans remain relative to the checkout root. -->

## Testing strategy

Use automated testing at multiple levels.

### Unit tests

Domain and Application logic should be testable without WPF or real external
systems.

### Integration tests

Test provider-specific implementations against controlled services/databases.

### Simulator tests

Use explicit simulators for unavailable production dependencies such as UDP
notification sources or UDC printing.

### UI tests

Use the dedicated Windows VM and UI automation.

Capture screenshots where visual verification is useful.

### Performance tests

Create repeatable benchmarks/soak tests for:

- TIFF/PDF loading;
- page switching;
- zoom/rotate;
- image conversion;
- thumbnail generation;
- large grids;
- save/export;
- printing;
- filesystem/network operations.

### Compatibility tests

SQL Server-specific tests must include compatibility assumptions for SQL Server
2008 R2.

PostgreSQL provider tests must be independent from SQL Server-specific SQL.
