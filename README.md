# OntologyMcp

<!-- mcp-name: io.github.Atypical-Consulting/ontology-mcp -->

An MCP server that gives AI agents durable context about their owner: identity, company, projects, and
the rules to follow. It replaces the agent's own memory. The data is a separate git repository of plain
Markdown (the *vault*), so it outlives any agent.

- **Two hops.** `AGENTS.md` (map) → `_index.md` (router) → one note. 64 × 64 entries, about 4,000 files.
- **A correction becomes a rule.** Rules are ADR files in `memory/`, loaded into every session they apply to.
  Giving the same correction twice is a failure: the rule is widened if the agent never received it, or made
  critical if it was ignored.
- **`memory/` stays small.** It holds the owner's corrections and the guardrails (irreversible actions, money,
  secrets, production). Other ways of working are notes in the folder of their subject, opened when needed.
- **It feeds itself.** The server reads finished Claude Code conversations and keeps what matters.
  Every change must quote the owner's own words; the code checks the quote and keeps it in the note.
- **It dreams.** Once a day at most, when rules have changed, it rereads them all and merges those that say the
  same thing. Quotes are kept, each merge is one commit, and a merge you revert is never tried again.
- **Several machines.** Each write is a commit. Machines merge through git, offline included.

Site: <https://atypical-consulting.github.io/OntologyMcp/>

## The vault

| Path | Content |
|---|---|
| `AGENTS.md`, `*/_index.md`, `memory/<scope>.md` | Generated map, routers and rule lists: never edit them |
| `memory/YYYYMMDD-*.md` | One rule per file, with its scope (`global`, `technique`, a project…) and every dated correction |
| `projets/<repo>/` | One folder per repository, matched by its name; `a-propos.md` says what it is |
| `methode*.md` | Ways of working in that folder. The session start names the ones that apply, without loading them |
| `technique/`, `agents/`, `entreprise/`, `moi/`… | What holds beyond one project; `technique/methode/` has one note per subject |

Notes stay under 6 KB. `## Citations` keeps the last five sentences of the owner a note comes from.

## Architecture

![Claude Code calls the MCP server over stdio; every write goes through Vault.Write into the Markdown vault, and a background loop syncs it with the git remote and captures finished conversations](docs/architecture.svg)

- **Read.** At the start of a session or a sub-agent, a hook runs `ontology-mcp context --hook`: it fetches the remote (3 s at most), then
  injects the rules that apply to the current project and a short map. Claude Code caps each hook, so a second one
  (`--part 2`) brings the rules that did not fit. The agent opens notes on demand.
- **Write.** The three writing tools and capture share `Vault.Write`: cross-process lock, change, indexes rebuilt,
  one commit. Notes that look like they hold a secret are refused, and so is a rewrite that drops the numbers, dates,
  `code` or links of a note (capture adds its text to the note instead).
- **Speak your language.** `moi/vocabulaire.md`, in the vault, links your words to those of the notes: `- k3s : kubernetes, k8s. Definition.`
- **Arrange.** `rangement.txt`, in the vault and optional, says what your own folders hold, one line each: `- band/ : gigs and songs`.
- **Refuse.** `interdits.txt`, in the vault, lists commands Claude Code must refuse, one permission rule per line
  (`Bash(tmutil deletelocalsnapshots*)`). `init --yes` adds them to each machine.
- **Background.** Every ten minutes and after each tool write, the server syncs with the remote. It also reads
  conversations idle for ten minutes and asks `claude -p` what to keep. It only runs while a session is open.

The reasons are in [`docs/adr/`](docs/adr).

## Install (macOS, Windows, Linux)

Needs the .NET 11 SDK, git and, for automatic capture, a signed-in `claude` CLI.

```bash
dotnet tool install --global OntologyMcp
ontology-mcp init https://github.com/<you>/<vault>.git        # shows what would change
ontology-mcp init https://github.com/<you>/<vault>.git --yes  # add --all-agents for Codex and OpenCode
```

On a machine that already has notes in Claude Code's memory, load them, then turn that memory off so that only one
remains. In `~/.claude/settings.json`, a longer retention also leaves capture time to read every conversation:

```bash
ontology-mcp import claude
```

```json
{ "autoMemoryEnabled": false, "cleanupPeriodDays": 365 }
```

To update, `dotnet tool update --global OntologyMcp`, then `ontology-mcp init --yes`, which adds what is missing.
Open sessions keep the previous version. From a clone, `dotnet run build.cs -- install` installs your local build.

## Commands

| Command | Purpose |
|---|---|
| `ontology-mcp` | MCP server over stdio: `search`, `read`, `remember`, `record_correction`, `retire` |
| `context [--hook] [--part 2]` | What an agent receives at session start, in two parts of 9,500 characters at most |
| `sync` / `lint` / `doctor` | Exchange with the remote / check the vault / health, use of the vault and repeated corrections |
| `bench [file]` | Does the search find the right notes? Reads `questions.tsv` in the vault: question, tab, expected note |
| `capture [--since-days N] [--max N] [--dry-run]` | Read past conversations now |
| `import claude`, `import <folder> --as-of DATE [--label NAME]` | Load existing notes, safe to run again |

## Settings

`config.json` in the local application data folder (`~/Library/Application Support/ontology-mcp` on
macOS, `%LOCALAPPDATA%\ontology-mcp` on Windows). All optional:

| Key | Default |
|---|---|
| `vault` | `~/ontology` |
| `claudeDirs` | `["~/.claude"]`, absolute paths; add one per Claude configuration folder |
| `extractor` | `claude -p --model sonnet …`; any command that reads a prompt on stdin and prints the JSON |
| `exclude` | `[]`, vault folders that capture and import never touch |
| `capture` | `true` |

## Undo

Every change is a commit naming the machine and the agent: `git -C ~/ontology log`, then `git revert`.

## License

[MIT](LICENSE)
