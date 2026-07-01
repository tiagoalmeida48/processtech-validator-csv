# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

ASP.NET Core Web API (net10.0) + a vanilla JS/HTML/CSS frontend (no build step, no framework) that validates and auto-corrects CSV files for Trijay's "ProcessTech" test-plan import format. All domain messages, UI copy, and the CSV schema itself are in Brazilian Portuguese (pt-BR) — keep new user-facing strings and column names consistent with that.

## Commands

- `dotnet run` (or `dotnet watch run` while iterating) — serves at `http://localhost:5080` (see `Properties/launchSettings.json`), Swagger UI at `/swagger`.
- `dotnet build`
- No test project exists in this repo.

## Architecture

`Program.cs` is minimal hosting: registers controllers + Swagger, serves `wwwroot/` as static files. No other middleware.

Request flow, in order (understanding the pipeline requires reading all of these together):

1. **`Controllers/ValidacaoController.cs`** — two endpoints under `api/validar`, both accept a raw JSON string body: a base64-encoded CSV, optionally prefixed with a data-URL marker (`"...base64,<data>"`). Decodes to bytes, then calls `ValidationService.Run(bytes)`.
   - `POST resultado` → JSON `ValidationOutcome` (counts + findings)
   - `POST arquivo` → the corrected CSV as a file download (UTF-8 with BOM)

2. **`Core/ValidationService.cs`** — the orchestrator, single entry point `Run(bytes)`:
   - `DetectEncoding` — sniffs UTF-8 BOM / valid UTF-8, else falls back to Latin1/Windows-1252.
   - `PreCleaner.Clean` — **physical-line-level** fixups, run *before* CSV parsing: joins physical lines that don't start a new logical record (a line only starts a new record if its first field is numeric — regex `^\s*\d+;`), and collapses runs of 3+ delimiters into a single space. Returns `LogicalLine`s plus auto-fix `Finding`s. The `cleanLines` list is kept and used later to map cleaned-file line numbers back to the original physical line numbers (`OrigLine`) for reporting.
   - `CsvParser.Parse` — a hand-rolled quote-aware tokenizer (not a library) run on the pre-cleaned text. Tracks embedded newlines inside quoted fields and malformed/stray quotes per record.
   - `Validate` — the fixed-schema domain checks: `ExpectedHeader` is a hardcoded 22-column pt-BR header describing a Ciclo/Plano/Pacote/Teste (Cycle/Plan/Package/Test) hierarchy. `CheckRule1` enforces that repeated order-keys at each of the three levels always carry the same description across rows. Per-field checks cover trailing whitespace and unbalanced/misplaced `[]` brackets. Column-count mismatches first try auto-repair via `CleanSeparators` (drops trailing/duplicate empty fields) before falling back to a manual error.
   - `SplitFindings` — merges `PreCleaner`'s actions with `Validate`'s findings, remaps line numbers back to the original file, and splits everything into **Auto** (`AutoFixed=true`, informational) vs **Manual** (needs a human). This Auto/Manual split — not `Severity` — is what drives the two sections in the UI.

3. **`Core/Models.cs`** — `Finding`/`Severity`/`CsvRecord`/`LogicalLine` are `internal` (engine-only); `ValidationOutcome`/`ReportItem` are the public API/JSON shape.

Frontend (`wwwroot/`, no build step): `app.js` converts the dropped file to base64 client-side and POSTs the raw string to the two endpoints; results render into two accordions matching the Auto/Manual split above.

## Repo-specific gotchas

- There is no `.gitignore`; `bin/` and `obj/` are committed. `dotnet build`/`dotnet run` will make tracked build-output files show as modified in `git status` — don't mistake that for real changes.
- `ValidadorCsv.csproj` targets `net10.0` only, even though SDKs 7–10 are installed on this machine. Don't add multi-targeting unless asked.
