---
id: 6
title: Keep only corrections and guardrails in memory
status: accepted
date: 2026-12-29
tags:
- rules
---

# Keep only corrections and guardrails in memory

## Context and Problem Statement

The import of Claude Code's memories turned every piece of advice into a rule: 385 of 415 rules came from it, 30 from real corrections. The rules that matter were drowned in project know-how.

## Considered Options

- Keep every rule in `memory/` and load them all (ADR 5)
- Keep in `memory/` what the owner said and what would be serious to forget, and turn the rest into notes

## Decision Outcome

Chosen option: **corrections and guardrails only**. The rest lives in `methode*.md`, in the folder of its subject. The session start names the files that apply instead of loading them. ADR 5 still holds for what remains in `memory/`.

## Consequences

- An agent must open a `methode` note to know it, so a convention can be missed. If the owner then corrects it, it becomes a rule: rules grow from use, not from imports.
- The importer asks for the same split. The model applies it, no code checks it.
- The second hook stays silent while the rules fit in the first part.
