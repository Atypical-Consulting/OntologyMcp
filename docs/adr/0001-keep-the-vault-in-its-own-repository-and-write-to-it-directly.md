---
id: 1
title: Keep the vault in its own repository and write to it directly
status: accepted
date: 2026-12-28
tags:
- persistence
---

# Keep the vault in its own repository and write to it directly

## Context and Problem Statement

Several agents, two Claude subscriptions and three computers (one on Windows) share the same context. It must survive a change of agent, work offline and fill itself without waiting for a review.

## Considered Options

- A database or hosted service
- Preview-by-default writes, as in AdrMcp
- Plain Markdown in a separate git repository, written directly

## Decision Outcome

Chosen option: **a separate git repository, written directly**. Each write is one commit naming the machine and the agent. Undo is `git revert`. Machines merge; the note with the newest `updated` wins and the other version stays in history. Indexes are regenerated, never merged.

## Consequences

- A wrong note is live until someone reverts it. Captured changes must therefore quote the owner's exact words, and secrets are blocked before the commit.
- The code repository holds no personal data and could be published.
