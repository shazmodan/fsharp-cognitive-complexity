# Progress — fsharp-cognitive-complexity

## Current
Milestone: M1 — Units and the complexity engine (pure) (branch feature/m1-units-complexity-engine)
Status: approved (reviewer round 2, security round 2); merging

## Milestones
- [x] M0 — Scaffolding and SDK spike (merged; reviewer approved in round 2, security approved in round 1)
  - [x] T0.1 Repo, CI, Fantomas, docs, agents
  - [x] T0.2 Spike (ADR-001..ADR-005)
  - [x] T0.3 Hello analyzer, packaged, loaded by the CLI in an integration test
## placeholder
- [ ] M1 — Units and the complexity engine (pure)
  - [x] T1.1 Units (modules, nested/namespaces, lets, members, rec groups, get/set properties)
  - [x] T1.2 Complexity per §4 with contributions (ADR-008)
  - [x] T1.3 docs/spec.md (64 examples) and SpecTests
- [ ] M2 — FCC001 analyzer
- [ ] M3 — FCC002–FCC004 and configuration
- [ ] M4 — Calibration
- [ ] M5 — Packaging, docs, release prep
- [ ] M6 — Gate runner integration (in agent-gates; needs agent-gates plan 05)

## Follow-ups (non-blocking review findings, ideas)
- M2 (security M1): sanitize and truncate unit names when they go into diagnostic messages (backtick names can hold control/bidi characters and newlines); report a diagnostic when a score is `Incomplete` and never treat an incomplete score as passing (security M1 round 2).
- M2: unit discovery in Units.fs (`declUnits`, `memberParts`, `bindingName`) recurses without a stack guard; its depth is bounded by what the FCS parser accepts. Add the guard (or catch) at the analyzer boundary, and document that scoring runs on the host's thread (review M1 round 2).
- M2: remove the FCC000 hello analyzer and `Units.topLevelBindings`/`NamedBinding` (ADR-006), together with their tests, when FCC001 replaces them.
- Deep-nesting regression test added in M1 (100 nested ifs, 2 000-stage pipeline); the walker recurses per nesting level, bounded by what the FCS parser accepts.
- Integration test helper resolves `dotnet` from PATH and reads output after the exit wait (security M0, low risk in tests).

## Notes for the next session
- Started before agent-gates plan 01 merged (ADR-005): agent-gates M1 is blocked on a human decision.
- The hello analyzer (FCC000) is scaffolding; replace it with FCC001 in M2.
