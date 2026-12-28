---
id: 2
title: Store corrections as date-prefixed ADRs
status: accepted
date: 2026-12-28
tags:
- rules
---

# Store corrections as date-prefixed ADRs

## Context and Problem Statement

A correction is a decision about how to work, and AdrMcp already searches, validates and lists decisions. Its sequential numbers would collide when two machines each create the next rule offline.

## Considered Options

- Sequential `NNNN-slug.md`, renumbered after a merge
- Date-prefixed `YYYYMMDD-slug.md`, which AdrMcp reads as log4brains files

## Decision Outcome

Chosen option: **date-prefixed files**. Scope and level are tags, and occurrences are lines of a `## Corrections` section, because AdrMcp drops frontmatter keys it does not know when it saves.

## Consequences

- Rules carry no numeric links, so AdrMcp's graph does not show relations between them.
- Merging two versions of a rule keeps the union of their occurrences.
