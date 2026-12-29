---
id: 7
title: Reach sub-agents and refuse in code what can be
status: accepted
date: 2026-12-29
tags:
- rules
---

# Reach sub-agents and refuse in code what can be

## Context and Problem Statement

Sub-agents do not run `SessionStart`: none of the 182 started since the install had received the rules. And a rule that was received is not always followed: with every correction in context, agents followed 55% of them, 70% when their work was also checked (arXiv 2606.13174, 19 tasks, authors' own tool).

## Considered Options

- Ask the main agent to pass the rules on
- A `PreToolUse` hook of our own, which would start .NET before every command
- The same two hooks on `SubagentStart`, and Claude Code's own `permissions.deny`

## Decision Outcome

Chosen option: **the same hooks on `SubagentStart`, and `permissions.deny`**. The refusals live in the vault, in `interdits.txt`, one Claude Code rule per line; `init --yes` copies them to each machine. They hold in bypass mode, for compound commands too.

## Consequences

- Up to two times 9,500 characters more per sub-agent. The built-in `web-fetch` agent only runs managed hooks, so it receives nothing.
- Only a rule that names an exact command can be refused. A script that hides the command gets through, so the written rule stays.
- Removing a line from `interdits.txt` does not remove it from a machine.
