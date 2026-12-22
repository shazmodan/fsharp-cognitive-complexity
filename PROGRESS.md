# Progress — fsharp-cognitive-complexity

## Current
Milestone: none open. Plan 02 is done
Status: `v0.1.0` is tagged (2026-12-21); not published on nuget.org. `publish.yml` publishes from `v0.1.1` on (ADR-014)

## Milestones
- [x] M0 — Scaffolding and SDK spike (merged; reviewer approved in round 2, security approved in round 1)
  - [x] T0.1 Repo, CI, Fantomas, docs, agents
  - [x] T0.2 Spike (ADR-001..ADR-005)
  - [x] T0.3 Hello analyzer, packaged, loaded by the CLI in an integration test
- [x] M1 — Units and the complexity engine (pure) (merged; reviewer and security approved in round 2)
  - [x] T1.1 Units (modules, nested/namespaces, lets, members, rec groups, get/set properties)
  - [x] T1.2 Complexity per §4 with contributions (ADR-008)
  - [x] T1.3 docs/spec.md (64 examples) and SpecTests
- [x] M2 — FCC001 analyzer (merged; reviewer and security approved in round 2)
  - [x] T2.1 CLI + editor analyzers (one pure function; same-diagnostics test with real contexts)
  - [x] T2.2 Messages per §5 with top contributors; §8 pattern tests (ADR-009)
  - [x] T2.3 docs/rules/FCC001.md
- [x] M3 — FCC002–FCC004 and configuration (merged; reviewer and security approved in round 2)
  - [x] T3.1 MatchNesting, parameter counting, line counting
  - [x] T3.2 One analyzer for FCC001–FCC004 (ADR-010)
  - [x] T3.3 fcc.json: strict, bounded, cached; per-rule enable and limit
- [x] M4 — Calibration (merged; reviewer approved in round 3, security in round 2)
  - [x] T4.1 scripts/calibrate.fsx + scripts/Calibrate; docs/calibration.md (443 files, 9 208 units)
  - [x] T4.2 Blinded judgement of 30 stratified pairs: 90 % agreement
  - [x] T4.3 Not needed (agreement ≥ 70 %)
  - [x] T4.4 FCC001 default lowered 15 → 6 (flags 5.4 % of units; ADR-011)
- [x] M5 — Packaging, docs, release prep (merged; reviewer and security approved in round 2)
  - [x] T5.1 README (install, CLI, Ionide, configuration, rules, scoring summary, calibration); rule docs FCC002–FCC004
  - [x] T5.2 Compatibility table
  - [x] T5.3 Tag v0.1.0 (2026-12-21, after the removal of FCC000, ADR-013)
- [x] M6 — Gate runner integration (in agent-gates: step `fsharp-analyzers`, merged there 2026-12-21)

## Follow-ups (non-blocking review findings, ideas)
- OWNER, for the first release: add the Trusted Publishing policy on nuget.org (README, "Publishing", step 1; steps 2 and 3, the environment `nuget` with its reviewer and the tag ruleset, were done on 2026-12-22: check that they still hold), then tag `v0.1.1` and approve the run.
- After the first release: the README's "Install" describes nuget.org instead of a local folder, with version 0.1.1 and a row in the compatibility table; agent-gates `docs/gate.md` names 0.1.1, and its tests can use the real package (ADR-023 there).
- FCC001 default lowered from 15 to 6 by the plan's calibration rule (ADR-011). Much stricter than other tools; the owner kept it on 2026-12-21.
- For agent-gates plan 05 / M6: a PR can loosen its own gate by editing `fcc.json`; the gate runner should read configuration from the base branch or flag `fcc.json` changes (security M3, ADR-010).
- Security M3 (accepted, optional): resolve the real path of fcc.json instead of checking links per directory.
- The symlink rejection test can only create a link where the OS allows it (Linux CI; Windows needs a privilege), so it is effectively Linux-only.
- Scoring runs on the analyzer host's thread; the stack guards make deep input report an incomplete score instead of overflowing (ADR-008, ADR-009).
- Deep-nesting regression test added in M1 (100 nested ifs, 2 000-stage pipeline); the walker recurses per nesting level, bounded by what the FCS parser accepts.
- M5 review round 2 (optional hardening): inline-flag check covers only code spans that start with `--`; flag regex skips digits and `--flag=value` forms; jsonc check does not assert the Ionide key names; clean-machine test still inherits NUGET_FALLBACK_PACKAGES / MSBUILD* variables (the feed-source assertion catches a wrong feed).
- Integration test helper resolves `dotnet` from PATH and reads output after the exit wait (security M0, low risk in tests).

## Notes for the next session
- Resume order (plans in C:\utveckling\plans, build order 01 → 05 → 02 → 03 → 04): plan 02 is done. The state of the other plans is in agent-gates/PROGRESS.md.
- First check that main's CI passed for the M5 merge (3b233f8).
- Cleanup left for the owner: %TEMP%\fcc-calibration and %TEMP%\fcc-calibration-* (calibration clones; deleting with rm -rf is not permitted to the agent).
