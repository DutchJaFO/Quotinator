# Vocabulary

This is the authoritative reference for abbreviations and domain terms used in this project.

**Policy:** Do not introduce a new abbreviation in code, comments, or documentation without adding
it to this file in the same commit. Domain terms that carry a project-specific meaning should also
be listed here, especially where a common word is used in a narrower sense than usual.

XML `<summary>` tags in source code are not affected by this policy: they are a build requirement
and follow standard C# documentation conventions.

---

## Abbreviations

| Abbreviation | Full form | Notes |
|---|---|---|
| API | Application Programming Interface | |
| ADR | Architecture Decision Record | See `docs/architecture-decisions/`. A short document capturing a significant technical decision: its context, what was decided, and the consequences. Numbered sequentially. |
| AST | Abstract Syntax Tree | Used in `docs/sql-safety.md` when describing SQL parser output. |
| CI | Continuous Integration | |
| CD | Continuous Delivery / Continuous Deployment | Used together as CI/CD in workflow docs. |
| CRUD | Create, Read, Update, Delete | Standard shorthand for the four basic data operations. |
| CSV | Comma-Separated Values | A flat, delimited text format for tabular data. Supported by the import endpoint (`POST /api/v1/import`) via the `Quotinator.Converters.Csv` plugin, in addition to Quotinator's canonical JSON schema. |
| CVE | Common Vulnerabilities and Exposures | The identifier scheme used by the National Vulnerability Database for publicly known security issues. |
| DI | Dependency Injection | Used throughout in the context of ASP.NET Core's built-in container. |
| DTO | Data Transfer Object | An object used to carry data between layers without exposing the domain model directly. |
| FK | Foreign Key | A database column referencing the primary key of another table. |
| GHSA | GitHub Security Advisory | GitHub's identifier scheme for security advisories, often paired with a CVE identifier. |
| HA | Home Assistant | The home automation platform. Quotinator ships as a Home Assistant add-on. |
| IL | Intermediate Language | The instruction set a .NET compiler emits into an assembly. The #313 guard's assembly analysis reads it to judge what a test actually constructs, whatever the source spelling. |
| ISO | International Organization for Standardization | Referenced in the context of ISO 639-1 (language codes) and ISO 8601 (date formats). |
| MCP | Model Context Protocol | The protocol used to expose Quotinator as a tool to AI assistants. |
| NVD | National Vulnerability Database | The US government repository of standards-based vulnerability management data. |
| PK | Primary Key | The unique identifier column on a database table. In this project always a UUID. |
| POCO | Plain Old CLR Object | A simple class with no framework base class or attributes required by its runtime behaviour: used here for JSON DTOs deserialized via `JsonSerializer`. |
| PR | Pull Request | A GitHub pull request proposing changes from one branch into another. |
| REST | Representational State Transfer | The architectural style used by the Quotinator HTTP API. |
| SMO | SQL Server Management Objects | Microsoft's .NET library for SQL Server administration. Mentioned in `docs/sql-safety.md` when explaining why the T-SQL parser was rejected. |
| SQL | Structured Query Language | |
| SSL | Secure Sockets Layer | Commonly used to mean TLS in configuration contexts; see TLS. |
| TLS | Transport Layer Security | The protocol securing HTTPS connections. |
| UI | User Interface | |
| UTC | Coordinated Universal Time | All timestamps in the database are stored in UTC. |
| UUID | Universally Unique Identifier | Version 4 (random) UUIDs are used as primary keys for all entities. |
| WAL | Write-Ahead Logging | The SQLite journal mode used by Quotinator. Improves concurrent read performance. |

---

## Domain terms

| Term | Definition |
|---|---|
| aggregate root | An entity that owns a cluster of related objects and is the single entry point for operations on that cluster. In the repository layer, an aggregate root repository may write to more than one table in a single transaction (see #75). |
| `character` | A fictional character in a film, series, book, or other fictional work who delivers a quote. Distinct from `person`. |
| content-equality comparison | A comparison whose answer decides whether a value is *unchanged*, as distinct from an identity or lookup comparison, which decides whether a value *matches* an existing row. The distinction decides whether capitalisation may be ignored: see ADR 024. A rule's staleness check and its already-applied check are both content-equality comparisons. |
| display-bearing field | A field whose stored value is shown to a person rather than used to identify or match a row: a quote's text, character and author; a Source title; a Series, Universe, Season or Person name. Capitalisation in such a field carries meaning, so a content-equality comparison over it is case-sensitive (ADR 024). Contrast a value drawn from a closed set (an id, an enum or status discriminator, a type, a language code), where it does not. |
| `ConflictRuleOutcome` | What a matched conflict-resolution rule found when judged against the current import (#374): `Apply` (stored value differs from what the rule wants; change it), `AlreadyApplied` (stored value already matches; nothing to do), `Stale` (the rule's incoming side has moved since authoring; hold for review, re-author the rule), or `Retirable` (the incoming side has moved *into* agreement; hold for review, but the remedy is deleting the rule instead). Replaces an earlier single `isStale` flag that conflated "already correct" with "cannot apply". |
| exception ending | Where a thrown exception finishes: handled at a point where a response could be formed (expected behaviour), or escaping a request, a thread or an unobserved task with nothing handling it (dangerous). Each ending has its own log line, and every line about one exception carries the same id, so the two are told apart by what follows the thrown line rather than by the throw itself (#397). See `docs/logging.md`'s *Exception lines*. |
| first-chance exception | The runtime's notification that an exception has been thrown, raised *before* any `catch` is searched for, so it says nothing about whether the exception will be handled, and its stack trace holds only the throwing frame. What `AppDomain.FirstChanceException` reports, and what the thrown line is written from. |
| integrity check | The comparison of a database's actual schema with the schema its own migration path defines, in every aspect measured: tables, columns, foreign keys, indexes, views and triggers, everything compared as written (#305). Something missing or different makes the database *not intact*, which degrades the application for the main database and serves the changelog from its JSON files for the changelog database; something extra is reported only. Runs at startup, after a Reset, and on request through `GET /api/v1/admin/database/integrity` or DbInspector's `integrity` command. |
| `ImportBatch` | A single import operation: one run of the seed script or one call to the import endpoint. Tracks the provenance of records. Distinct from `SeedBatch`. |
| junction table | An associative table that implements a many-to-many relationship by holding pairs of foreign keys (e.g. `QuoteTag` linking `Quotes` to `Tags`). All junction tables in Quotinator extend `RecordBase`: see ADR 002. |
| key ring | The set of ASP.NET Core DataProtection keys that protect cookies, antiforgery tokens and the state of an open page. Kept in `keys/` inside the data directory, or in memory when that folder cannot be created or written (#454). Unrelated to the admin API key and to database keys. |
| Knowledgebase | Quotinator's user-facing answer store: diagnostics (what a message means and what it costs), questions, and guides, under one lookup mechanism. Narrower than "documentation": the Knowledgebase is what an *operator* consults about a running instance, not how the software is built. See `docs/knowledgebase.md`. |
| diagnostic code | A Knowledgebase identifier of the form `QTN-<AREA>-<NNN>` (e.g. `QTN-DB-014`), carried by a log line, health response, notification body and degraded UI alike so one condition is looked up the same way everywhere. Unique and permanent; never reused. See `docs/knowledgebase.md`. |
| status code | A reusable Knowledgebase marker of the form `QTN-<STATUS>` (e.g. `QTN-INV`), stating that a condition is already known, under investigation, or expected. Shared by many conditions, unlike a diagnostic code. See `docs/knowledgebase.md`. |
| `person` | A real-world individual (author, public figure) who said or wrote a quote. Distinct from `character`. |
| `ResolvedToExisting` | The outcome of an import action whose fields *did* differ from what arrived, but whose resolution settled on the values already stored, so nothing is written differently (#377). Distinct from `Unchanged` (the file and the database agreed to begin with), from `Modified` (a write actually happened), and from `Skipped` (a real difference discarded by a `Skip` policy rather than resolved away). Terminal: staged `Applied`, so it is never applied and leaves no change-log entry. |
| `RecordBase` | The abstract base class for all database-backed entities. Provides a UUID primary key and soft-delete audit columns (`DateCreated`, `DateModified`, `DateDeleted`, `IsDeleted`). |
| `SafeValue<T>` | A wrapper for database column values that may be imprecisely formatted (e.g. a date stored as `"1994"` rather than a full timestamp). Preserves the raw string alongside the parsed value. |
| `Season` | An ordered grouping of Sources within a Series (see ADR 011): a television series' seasons, but deliberately not television-specific: a magazine's volumes or a podcast's seasons fit the same shape. Keyed by (`SeriesId`, `Number`) rather than a name, since an ordinal only identifies a season within its parent. |
| schema snapshot | An engine-neutral description of a database's schema (`SchemaSnapshot`): its tables with their columns, foreign keys and indexes, and its views and triggers, as plain values. The integrity check compares two of them; only the reader that produces one knows the engine (ADR 003, design goal 5). |
| `SeedBatch` | A group of source files processed together in a single seeding run, sharing a duplicate-resolution policy. Distinct from `ImportBatch`. |
| `source` | In the quote schema, `source` refers to the media title or occasion from which a quote is drawn: a film title, book title, TV series, or speech event. It does **not** mean an import data source. |
| `type` | The classification of a quote's origin. Valid values: `movie`, `tv`, `anime`, `book`, `person`. |
