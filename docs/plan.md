# 02 — F# complexity analyzers

**Repo:** `fsharp-cognitive-complexity` (new; separate because FSharp.Analyzers.SDK pins an exact FCS version).
**Read first:** `00-shared-workflow.md`.
**Package:** `FSharp.CognitiveComplexity.Analyzers` · **Diagnostic prefix:** `FCC`
**Integration milestone** (M6) happens in the `agent-gates` repo.

---

## 1. Purpose

A set of FSharp.Analyzers.SDK analyzers that measure **readability the way F# is actually written**: cognitive complexity, `match` nesting depth, parameter count and function length. Results appear as squiggles in Ionide / VS Code (editor analyzers) and as CLI output and SARIF in CI (CLI analyzers).

**Unique selling point:** FSharpLint has cyclomatic complexity, but nothing models F# readability. Generic rules miscount F#: a long `|>` pipeline is easy to read and should cost nothing; a `match` inside a `match` inside a lambda is hard to read and should cost a lot; a `task { }` wrapping a whole function should not count as nesting. Every diagnostic includes a **breakdown** ("+5 nested match at line 101"), so the reader (human or agent) knows exactly what to simplify.

**Value:** gives F# the readability feedback that C# gets from Sonar, in the editor and in CI.

## 2. Scope

**In v1:** FCC001 cognitive complexity, FCC002 match nesting depth, FCC003 parameter count, FCC004 function length; thresholds configurable; editor + CLI analyzers; SARIF via the SDK's CLI; calibration against real F# code.
**Not in v1:** code fixes, C#, type-aware metrics, cyclomatic complexity (FSharpLint has it).

## 3. Pre-made decisions

| Topic | Decision |
|---|---|
| Engine | FSharp.Analyzers.SDK; metrics computed from the **untyped AST** (`ParseFileResults.ParseTree`) only. Type information is not needed for v1 and keeps the analyzers fast. |
| Unit of measurement | Each **top-level** `let` binding in a module (functions *and* values, since F# web handlers are often values), and each `member`/`static member`/`override`/`interface` implementation member in a type. Inner functions and lambdas are scored **inside** their enclosing top-level unit. |
| Thresholds (defaults) | FCC001 > 6 (15 before calibration, ADR-011) · FCC002 depth > 2 · FCC003 > 5 parameters · FCC004 > 40 lines. |
| Severity | Warning (users can raise to error via the SDK CLI's options). |
| Config | **Spike** whether the current SDK supports analyzer configuration (e.g. via `.editorconfig` or CLI properties). If not, read `fcc.json` found by walking up from the analyzed file's directory, stopping at the first directory containing `.git`. Cache by path + last-write time. |
| Message format | Stable and machine-parseable (the gate runner parses it; §8). |
| Spec | The scoring rules in §4 are the spec. Calibration (M4) may change them **only through an ADR** that updates `docs/spec.md` and the spec tests together. |

## 4. Cognitive complexity for F# — specification (v1)

Based on the three principles of cognitive complexity (G. Ann Campbell, SonarSource, 2017): ignore shorthand that makes code readable; +1 for each break in linear flow; extra cost for flow breaks that are nested.

Let **N** be the current nesting level (starts at 0 in the body of a top-level unit).

### 4.1 Structural increments: +1 + N
| Construct | Notes |
|---|---|
| `if … then` | The first `if` of a chain. |
| `match` / `match!` / `function` | **Once per match**, regardless of number of cases. A flat 10-case match on a DU costs +1+N. |
| `try … with` | +1+N for the `with` handler. `try … finally` costs 0. |
| `for`, `for … in`, `while`, `while!` | |

### 4.2 Hybrid increments: +1 (no nesting penalty)
| Construct | Notes |
|---|---|
| `elif` / `else if` | F# parses `elif` as an `IfThenElse` in the else branch. Detect this shape and score it as a chain link (+1), **not** as a nested `if`. |
| `else` | +1 for a final `else` of an `if` chain. |

### 4.3 Fundamental increments: +1 (no nesting penalty)
| Construct | Notes |
|---|---|
| Boolean operator sequences | +1 per run of the same operator (`&&` or `||`); +1 again each time the operator changes. `a && b && c` = +1; `a && b \|\| c` = +2. `not` costs 0. |
| `when` guard | +1 per guard. |
| Recursion | +1 per call to a `let rec` binding from inside its own body (including the `and` group). |

### 4.4 Nesting level increases (no increment by itself)
N increases by 1 inside: branches of `if`/`elif`/`else`; match case bodies; `with` handler bodies; loop bodies; **lambdas** (`fun`); **inner functions** (let-bound with parameters, inside a unit); object expressions.

### 4.5 Free (0, no nesting)
Pipelines and composition (`|>`, `||>`, `>>`, `<|`), computation expression builders and their bodies (`task {}`, `async {}`, `result {}`, `seq {}`), `let!`/`do!`/`use!`/`and!`, `use`, active pattern **usage** in match cases, records/unions/tuples construction, `Option.map`-style calls (the lambda inside still nests), `try … finally`, sequential expressions.

Active pattern **definitions** are units of their own if top-level.

### 4.6 Examples (each must be a spec test)
```fsharp
// 0
let total items = items |> List.filter isActive |> List.sumBy price

// 1: match (+1)
let describe = function Red -> "r" | Green -> "g" | Blue -> "b"

// 4: if (+1), elif (+1), elif (+1), else (+1)
let grade s = if s > 90 then A elif s > 80 then B elif s > 70 then C else F

// 3: match (+1), nested match in case body (+1 +1 nesting)
let f a b = match a with Some x -> (match b with Some y -> x + y | None -> x) | None -> 0

// 3: List.map lambda nests; if inside lambda (+1 +1), else (+1)
let g xs = xs |> List.map (fun x -> if x > 0 then x else -x)

// 2: match (+1), when guard (+1)
let h x = match x with n when n > 0 -> "pos" | _ -> "non-pos"

// 1: task CE costs nothing; match! inside at nesting 0 (+1)
let run () = task { match! load () with Ok v -> return v | Error e -> return failwith e }
```
`docs/spec.md` must contain at least 40 such examples covering every row of §4.1–4.5, including: `elif` chains vs genuinely nested `if`, mixed boolean operators, mutual recursion, inner function containing a match, object expressions, `try/with` inside `task {}`, and a 200-line flat DU match.

## 5. Other rules

| ID | Default | Rule | Message format |
|---|---|---|---|
| FCC001 | > 6 (ADR-011) | Cognitive complexity of a unit | `Cognitive complexity of '<name>' is <value> (limit <limit>). Top contributors: +<k> <construct> at line <l>; …` (max 5 contributors, largest first) |
| FCC002 | > 2 | Match nesting depth: count `match`/`function`/`match!` nested lexically inside another match's case body (lambdas in between still count). A single match has depth 1. | `Match nesting depth in '<name>' is <value> (limit <limit>) at line <l>` |
| FCC003 | > 5 | Parameters of a unit: all curried groups, each tuple element counts (`let f a (b, c) d` = 4). Members: exclude `this`/self identifier. Unit `()` = 0. | `'<name>' has <value> parameters (limit <limit>); consider grouping them in a record` |
| FCC004 | > 40 | Length of a unit in lines, excluding blank lines and comment-only lines | `'<name>' is <value> lines long (limit <limit>)` |

Range of each diagnostic: the unit's **name identifier** (not the whole body), so squiggles stay readable. FCC002 points at the offending match keyword.

`<name>` is the unit's name as written (`validateSession`, `TokenService.Validate`). For anonymous values (`let _ = …`) use `<anonymous at line l>`.

## 6. Architecture

```
src/FSharp.CognitiveComplexity/              (pure library, no SDK dependency)
  Units.fs          ParsedInput -> Unit list { Name; Range; Body: SynExpr; Params: int; Lines: int }
  Complexity.fs     SynExpr -> Score { Total; Contributions: (construct * increment * range) list }
  MatchNesting.fs   SynExpr -> max depth + range
  Metrics.fs        Unit -> Metrics
src/FSharp.CognitiveComplexity.Analyzers/    (SDK wiring, config, messages)
  Config.fs
  Messages.fs
  Analyzers.fs      [<CliAnalyzer>] and [<EditorAnalyzer>] entry points
tests/FSharp.CognitiveComplexity.Tests/
  SpecTests.fs      generated from docs/spec.md code blocks (each block has an expected-score comment)
  …
scripts/calibrate.fsx
docs/spec.md, docs/rules/FCC00x.md, docs/calibration.md
```

Keeping the scoring in a library without the SDK dependency means it can be tested quickly and reused (e.g. by Floorplan to colour modules by complexity later).

**Spec tests from docs:** a test parses `docs/spec.md`, finds every fenced F# block preceded by a line `<!-- expect: FCC001=<n> -->` (and optionally other metrics), scores the block and asserts. Docs and behaviour cannot drift.

## 7. Trust model

Analyzers run inside the editor and the SDK CLI and see only the AST. They must not touch the file system except reading `fcc.json` (if that config route is chosen), must not start processes, and must not make network calls. Config parsing must be strict and bounded (max 64 KB file). The security reviewer should check that a hostile `fcc.json` (huge numbers, deep nesting, wrong types) cannot crash or hang the editor: invalid config → fall back to defaults and emit one info diagnostic.

## 8. Gate runner contract

The gate runner (plan 05) parses FCC messages with these exact patterns to attach `metric.value` and `metric.direction=higher-is-worse`:
- FCC001: `^Cognitive complexity of '(.+)' is (\d+) \(limit (\d+)\)`
- FCC002: `^Match nesting depth in '(.+)' is (\d+)`
- FCC003: `^'(.+)' has (\d+) parameters`
- FCC004: `^'(.+)' is (\d+) lines long`

A test in this repo asserts that real messages match these patterns. Changing a message format is a breaking change (major version).

## 9. Milestones

### M0 — Scaffolding and SDK spike
- T0.1 Repo per 00 §1–2 (private GitHub repo, CI, Fantomas, docs, agents). Copy this plan to `docs/plan.md`.
- T0.2 **Spike** (record everything in `DECISIONS.md`):
  - current FSharp.Analyzers.SDK version, the FCS version it pins, analyzer function signatures and attributes for CLI and editor analyzers, `Message` shape;
  - the `fsharp-analyzers` CLI tool: how to point it at a project and an analyzers path, SARIF report option, severity override options;
  - analyzer package layout and which dependencies must be excluded from the package;
  - configuration support (editorconfig / properties) vs the `fcc.json` fallback;
  - how Ionide loads analyzers from a NuGet package today.
- T0.3 A "hello" analyzer that flags any binding named `todo`, packaged, loaded by the CLI against a fixture project in an integration test.

Acceptance:
- Integration test: `dotnet fsharp-analyzers` with the packed analyzer on `tests/fixtures/Hello` reports exactly one diagnostic at the right range, and writes SARIF that parses.
- Target framework of the analyzer assembly matches the SDK's requirement (documented in ADR).

### M1 — Units and the complexity engine (pure)
- T1.1 `Units`: modules (incl. nested and namespace-qualified), top-level lets, type members, `let rec … and …` groups, properties with getters/setters (each accessor is part of one unit).
- T1.2 `Complexity` implementing §4 exactly, with contributions recorded.
- T1.3 `docs/spec.md` with ≥40 examples and the spec-test generator.

Acceptance:
- All spec examples pass.
- Property test (FsCheck, generated small ASTs or source templates): adding a pipeline stage never changes the score; wrapping a body in `task { }` never changes the score; wrapping an `if` in a lambda increases its contribution by exactly 1.
- `if … elif … elif … elif … else` scores exactly 5 (+1 if, +3 elif, +1 else), the same at any depth of the chain, and never a nested score.
- A 2 000-line file with 200 functions is scored in < 200 ms (test budget 1 s).

### M2 — FCC001 analyzer
- T2.1 CLI analyzer + editor analyzer for FCC001 using the library.
- T2.2 Messages per §5 including top contributors.
- T2.3 `docs/rules/FCC001.md` with how to reduce complexity in F# (extract functions, active patterns, `Result`/`Option` combinators, lookup tables instead of `elif` chains) and what not to do (don't split into meaningless helpers to dodge the number).

Acceptance:
- Fixture project with functions at 14, 15, 16 → exactly one FCC001 (for 16) at the name identifier range.
- Message matches the §8 pattern (test).
- Editor analyzer produces the same diagnostics as the CLI analyzer for the fixture (test calls both entry points with the same context where the SDK allows; otherwise document).

### M3 — FCC002–FCC004 and configuration
- T3.1 `MatchNesting`, parameter counting, line counting.
- T3.2 Analyzers for FCC002–FCC004.
- T3.3 Configuration (per spike decision), strict, with defaults; per-rule enable/disable and thresholds.

Acceptance:
- Each rule: fixture at limit (no diagnostic) and limit+1 (one diagnostic).
- FCC003: `let f a (b, c) d`=4; `member this.M(a, b)`=2; `let f () = …`=0; `static member Create(x) y`=2.
- FCC004 ignores blank and comment-only lines; counts lines of multi-line strings.
- Invalid config (wrong type, negative threshold, 10 MB file) → defaults + one info diagnostic, no exception (tests for each).

### M4 — Calibration
- T4.1 `scripts/calibrate.fsx`: clones a fixed list of public F# repos at **pinned commit SHAs** into a temp dir (network allowed here, never in tests), runs the scorer over all `.fs` files, and writes `docs/calibration.md`: distribution of scores (percentiles p50/p90/p99), top 20 units with scores and links to the exact lines on GitHub.
  Suggested corpus: Fantomas, FsToolkit.ErrorHandling, Giraffe, FsCheck, Argu. Record the SHAs in the script.
- T4.2 **Blinded readability judgement:** take 30 random pairs of units from the corpus with a score difference ≥ 5. Give each pair (code only, no scores, random order) to the `reviewer` subagent, asking "which is harder to understand, A or B?". Record agreement between the judgement and the score ordering.
- T4.3 If agreement < 70 %, propose spec changes as ADRs, update spec + tests, re-run. At most two iterations; then record the result honestly and continue.
- T4.4 Re-check defaults: the FCC001 default should flag roughly the top 5–10 % of units in the corpus; adjust the default via ADR if far off.

Acceptance:
- `docs/calibration.md` exists with the distribution, top-20 list, pair-judgement results and agreement rate, and the commit SHAs used.
- Any spec change is in an ADR and covered by updated spec tests.
- The calibration script is not part of the test suite and CI never runs it.

### M5 — Packaging, docs, release prep
- T5.1 Package per spike findings; README with install for the CLI, Ionide setup, config reference, rule table, the §4 summary, and calibration results.
- T5.2 Compatibility table: analyzer version ↔ SDK version ↔ `fsharp-analyzers` CLI version.
- T5.3 Tag `v0.1.0` after merge.

Acceptance:
- Clean-machine test in CI: install the packed analyzer from a local feed into a fresh fixture project, run the CLI, get the expected diagnostics and SARIF.
- README snippets validated by a test (JSON parses, command flags exist).

### M6 — Gate runner integration (in `agent-gates`)
Work in the `agent-gates` repo, following its `PROGRESS.md` and the normal loop.
- T6.1 Builtin step `fsharp-analyzers` in `AgentGates.Gate`: for each F# project in the solution (test projects excluded unless configured), run the SDK CLI with the configured analyzers path and `--report {out}/<project>.sarif`; ingest SARIF.
- T6.2 Attach `metric.value`/`metric.direction` to FCC findings using §8 patterns; other analyzers' findings pass through untouched.
- T6.3 Mark the step baselineable; `gate init` adds it when F# projects exist and prints install instructions.
- T6.4 Hints for FCC001–FCC004 in `Hints.fs`.

Acceptance:
- Gate fixture: main has a function at complexity 12; branch makes it 23 → one `worsened` regression "was 12 on main"; branch makes an unrelated change → no regression.
- If the analyzer package or CLI is missing → `GATE002`-style error with install instructions, not a crash.

## 10. Definition of done (v1)

M0–M6 merged; `v0.1.0` tagged in this repo; spec tests generated from `docs/spec.md`; calibration documented; gate integration merged in `agent-gates`.

## 11. Future work

Code fixes (extract function), type-aware rules (e.g. count CE-specific constructs differently per builder), a cyclomatic metric for comparison, reuse of the scoring library in Floorplan to colour modules.
