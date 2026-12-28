---
id: 4
title: Merge rules in a daily dream without review
status: accepted
date: 2026-12-28
tags:
- rules
---

# Merge rules in a daily dream without review

## Context and Problem Statement

Capture reads one conversation at a time, so the same rule can be recorded in several projects with different words. Nothing rereads the rules together. The owner does not want to start or review this work.

## Considered Options

- A command, or a branch to review
- An automatic pass that writes directly

## Decision Outcome

Chosen option: **an automatic pass**, in the background loop, at most once a day per machine and only if the rules changed. A dream has no owner quote to rely on, so the code limits what it can do:

- the model only names a group and words it; the oldest rule survives, so two machines cannot retire each other's choice;
- a rule spreads beyond its projects only if three projects gave it, or if it already applied more widely;
- every quote is kept, numbers and `code` must survive, and merged rules are deprecated, never deleted;
- one commit per merge, ten per dream, and a merge that was reverted is not tried again.

## Consequences

- A wrong merge is live until someone reverts it.
- Notes are not consolidated. Add them when `## Ajout du` sections pile up.
