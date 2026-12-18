# Progress — fsharp-cognitive-complexity

## Current
Milestone: M1 — Units and the complexity engine (pure)
Status: not started

## Milestones
- [x] M0 — Scaffolding and SDK spike (merged; reviewer approved in round 2, security approved in round 1)
  - [x] T0.1 Repo, CI, Fantomas, docs, agents
  - [x] T0.2 Spike (ADR-001..ADR-005)
  - [x] T0.3 Hello analyzer, packaged, loaded by the CLI in an integration test
## placeholder
- [ ] M1 — Units and the complexity engine (pure)
- [ ] M2 — FCC001 analyzer
- [ ] M3 — FCC002–FCC004 and configuration
- [ ] M4 — Calibration
- [ ] M5 — Packaging, docs, release prep
- [ ] M6 — Gate runner integration (in agent-gates; needs agent-gates plan 05)

## Follow-ups (non-blocking review findings, ideas)
- M1: unit extraction must not overflow the stack on deeply nested modules/expressions (security M0); add a deep-nesting regression test.
- Integration test helper resolves `dotnet` from PATH and reads output after the exit wait (security M0, low risk in tests).

## Notes for the next session
- Started before agent-gates plan 01 merged (ADR-005): agent-gates M1 is blocked on a human decision.
- The hello analyzer (FCC000) is scaffolding; replace it with FCC001 in M2.
