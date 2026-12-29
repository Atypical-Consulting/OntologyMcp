---
id: 8
title: Name the owner's words in one vocabulary note
status: accepted
date: 2026-12-29
tags:
- search
---

# Name the owner's words in one vocabulary note

## Context and Problem Statement

The search matches words. The owner says "kubernetes" where the note says "k3s", and "reset" where it says "redémarrages": at least 3 of the 6 misses on 32 real questions came from that.

## Considered Options

- Synonyms in the description of each note
- Vectors
- One ubiquitous language: a single note, one line per term

## Decision Outcome

Chosen option: **one note, `moi/vocabulaire.md`**, with lines such as `- k3s : kubernetes, k8s. Definition.` A query that holds a synonym also searches for the term, never the reverse. `search` shows the lines a query names, so the agent reads the definition too.

Measured with `bench`, without and with 16 terms:

| Questions | In the first 8 | First |
| --- | --- | --- |
| 32 known when the terms were written | 26, then 30 | 13, then 16 |
| 16 picked afterwards | 13, then 13 | 6, then 7 |

## Consequences

- The gain is only shown on questions the terms were written for. On new ones nothing got worse, and little got better.
- So capture does not propose terms: a term is added by hand after a miss.
- One vocabulary for every project. Split it when a word really has two meanings.
