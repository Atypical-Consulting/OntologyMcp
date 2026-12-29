---
id: 5
title: Load every rule through two hooks
status: accepted
date: 2026-12-29
tags:
- rules
---

# Load every rule through two hooks

## Context and Problem Statement

Claude Code caps the output of a hook at 10,000 characters. With 118 rules applying to a repository, 37 were left out, among them 24 of the 25 general ones, because they were sorted last.

## Considered Options

- Retrieve the rules that look relevant to each prompt
- Load everything, through a second `SessionStart` hook

## Decision Outcome

Chosen option: **load everything**. The cap applies to each hook, not to their sum. A rule such as "never print a key" shares no word with the prompts it applies to, so a search would miss it. For 29 corrections, showing only the relevant ones did no better than showing all (54.0% against 55.0% followed, arXiv 2606.13174). General rules come first, then the project, then the technical ones.

## Consequences

- Up to 9,500 more characters per session, only when the first part is full.
- The hooks have no matcher, so the rules also come back after a compaction.
- Loading is not obeying: no study found measures more than 50 real rules in a coding agent. ADR 7 adds refusals in code.
- About 200 rules fit. Beyond that, the second part says how many are missing.
- `ontology-mcp init --yes` must run again on each machine to add the second hook.
