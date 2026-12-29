# CLAUDE.md

MCP server (.NET 11, stdio) over a Markdown vault that lives in **another** repository. Never commit
personal data here, tests included.

- `Tools/OntologyTools.cs`: the five tools. Adding one costs context in every session, so justify it.
- `Services/Vault.cs`: every write goes through `Vault.Write` (cross-process lock, reindex, commit).
- `Services/IndexBuilder.cs`: indexes are a pure function of the notes. No dates, stable order, or machines
  would commit against each other forever.
- `Services/Search.cs`: run `ontology-mcp bench` before and after changing it.
- `Services/GitSync.cs`: merge, never rebase. Network calls stay outside the vault lock.
- `Services/Rules.cs`: rules must stay readable by `adr-mcp` (see `docs/adr/0002`).
- `Services/ClaudeTranscriptReader.cs`: the only code that knows Claude Code's private transcript format.
- `Services/Dream.cs`: the model only groups and words rules; survivor, scope and quotes are decided in code.
- `Services/Capture.cs`: a change without an exact quote of the owner is rejected in code, not in the prompt.

The code must run on Windows: no shell, no POSIX path, `/` in vault paths, LF files.

`dotnet run build.cs -- test` runs what CI runs (Linux, Windows and macOS); `.actrc` says how to run the Linux job
locally. Package versions live in `Directory.Packages.props`, also for `build.cs`.

Commits follow Conventional Commits: release-please derives the version and `CHANGELOG.md` from them.

Decisions are in `docs/adr/`. Those tagged `subject:*` are portfolio decisions, copied verbatim with their portfolio
number (in `docs/adr/portfolio/` when the number was taken): never edit them here. This repository's own
ADRs continue from 0008, whatever number `adr-mcp` suggests.
