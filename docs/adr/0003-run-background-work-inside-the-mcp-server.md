---
id: 3
title: Run background work inside the MCP server
status: accepted
date: 2026-12-28
tags:
- host
---

# Run background work inside the MCP server

## Context and Problem Statement

Sync and capture must run unattended on macOS and Windows. Claude Code gives SessionEnd hooks about 1.5 seconds, too short for an LLM call.

## Considered Options

- launchd and the Windows Task Scheduler
- A SessionEnd hook
- A hosted service in the MCP server, guarded by a file lock

## Decision Outcome

Chosen option: **a hosted service in the server**, every ten minutes, one capture per machine at a time. It scans transcripts that have been idle for ten minutes.

## Consequences

- One code path for every OS and nothing to install.
- The last conversation of a machine is captured when the next session starts there. Add a scheduler if that delay hurts.
