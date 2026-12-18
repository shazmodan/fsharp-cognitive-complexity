# Decisions

## ADR-010 — FCC002–FCC004, configuration and one analyzer (2026-12-18)
Context: M3 adds three rules and `fcc.json` configuration (ADR-004); plan §5 leaves some counting details open.
Decision:
- One analyzer (`FccAnalyzers`: `fccCli`/`fccEditor`) computes all enabled rules from one unit discovery and reports a rejected configuration once per file. It replaces the M2 `fcc001Cli`/`fcc001Editor` entry points; the editor-equals-CLI test now calls the new ones.
- FCC002 counts `match`/`match!`/`function` nested in case bodies and `when` guards of other matches (lambdas in between count); a match in another match's scrutinee is not nested. The diagnostic points at the first deepest match keyword. Walked iteratively.
- FCC003 counts every curried group and tuple element (nested tuples flattened), `()` counts 0, named arguments count one each; a property counts its accessor with the most parameters; a lambda that is a value's body declares no parameters.
- FCC004 counts the lines from the unit's first line (its head) to its last that hold code: a line is blank or comment-only when every non-whitespace character is inside a comment (comments from the parse trivia); lines inside a multi-line string always count. `CodeUnit.Range` is the binding with its body (`RangeOfBindingWithRhs`).
- `fcc.json`: `{ "rules": { "FCC00n": { "enabled": bool, "limit": 1..100000 } } }`, every key optional; unknown keys, duplicate keys, wrong types, non-integer or out-of-range limits, comments, trailing commas and nesting deeper than 8 are errors; at most 64 KB (read with a bounded buffer). The file is found walking up from the analyzed file's directory and not above the first directory containing `.git`; results are cached by path, last-write time and length. A rejected file gives defaults plus one Info diagnostic `FCC099` at the start of each analyzed file, with the path and reason sanitized like names. Severity overrides stay with the SDK CLI (`--treat-as-*`).
- `Syntax.children` is the single exhaustive list of sub-expressions; Complexity's generic case, MatchNesting and Metrics use it.
Deviation from plan: no.

## ADR-009 — FCC001 analyzer details (2026-12-18)
Context: M2 wires FCC001 into the SDK. Unit names come from source (backtick names can hold any character) and go into messages that end up in CI logs; scores can be incomplete (ADR-008).
Decision:
- The CLI and editor entry points call one pure function on `ParseFileResults.ParseTree`; a test builds both contexts from one real FCS check and asserts identical diagnostics.
- Names in messages are sanitized (control, format/bidi, line/paragraph separators and unpaired surrogates removed) and truncated to 100 UTF-16 code units with `…`.
- An incomplete score is always reported as FCC001, with a message that states a lower bound and deliberately does not match the §8 pattern, so the gate runner attaches no metric. If unit discovery itself runs out of stack, one FCC001 is reported at the start of the file.
- The incomplete-score message starts with "Incomplete cognitive complexity:", so no §8 pattern can match it whatever the name contains (security review M2: a name like ``x' is 0 (limit 99)`` would otherwise forge a passing value); the gate runner sees such a unit as an FCC001 warning without a metric. In the normal message the §8 regex's greedy name group takes the last `is N (limit M)`, which the analyzer writes, so a name cannot change the value read.
- Markdown and mention syntax in names (`[x](url)`, `@team`, `#1`) is kept; consumers that render messages as Markdown must escape them. Known blank-rendering letters (Hangul fillers, Khmer inherent vowels, braille blank) are removed; this list is best-effort and the impact of a blank-looking name is cosmetic. `bindingName` recurses only in tail position (`Typed`/`Attrib` chains), so deep patterns cannot exhaust the stack.
- `fcc001Messages` never throws except fatal exceptions and cancellation (`failClosed`, tested directly): any other exception becomes one FCC001 at the start of the file naming the exception type. The hello analyzer returns nothing on any non-fatal exception.
- The editor-equals-CLI test feeds both entry points one shared FCS parse and check of the fixture as a script; the real CLI's context building is covered by the integration test.
- The limit is the constant 15 until configuration arrives in M3.
- The FCC000 hello analyzer stays registered for now: removing it means deleting its tests, which needs the owner's approval (recorded in PROGRESS.md for before release).
Deviation from plan: no.

## ADR-008 — Scoring interpretations, unit details and stack safety (2026-12-18)
Context: M1 implements plan §3 and §4. Review round 1 found that two first-draft interpretations (unit-level lambdas did not nest; `else⏎if` counted as nested) changed §4, so they were dropped: §4 is followed literally where it is precise. The remaining points are what §4 leaves open; each has an example in docs/spec.md ("Interpretation notes").
Decision:
- Chain links follow the tree shape (§4.2): any `if` directly in an `else` branch is a link, whatever the layout; `else (if …)` is nested. Every lambda nests (§4.4), including a unit's whole body; curried lambdas nest once.
- Boolean sequences are counted over a maximal `&&`/`||` expression, looking through parentheses; `not (…)` operands start a new expression.
- Recursion counts calls (§4.3), including partial application, not functions passed as values. A local `let`/`let rec` of the same name shadows the group name in its body and the code after it; lambda parameters and pattern variables do not shadow (untyped AST; rare in practice).
- `when` guards are scored at the nesting level of the case body; conditions and match scrutinees at the current level. Loops inside list/array/sequence expressions count as loops.
- Units also include `let` bindings in classes and members of records, unions and exceptions; class `do` and module-level `do` are not units. A property's getter and setter are one unit. `CodeUnit` keeps `Bindings` so FCC003/FCC004 (M3) can be computed from them, instead of the `Params`/`Lines` fields sketched in plan §6.
- Stack safety (security review M1): statement lists, `elif` chains and boolean chains are walked iteratively; every other recursive step calls `RuntimeHelpers.EnsureSufficientExecutionStack`, and on `InsufficientExecutionStackException` scoring stops with `Score.Incomplete = true` and the contributions found so far. A StackOverflowException would kill the editor.
Deviation from plan: no for scoring; the `CodeUnit` shape differs from the §6 sketch, and `Score` has an extra `Incomplete` field.

## ADR-007 — Locked restores from nuget.org only (2026-12-18)
Context: security review M0: versions are pinned but transitive dependencies are not, and the feed is not mapped.
Decision: `RestorePackagesWithLockFile` with committed `packages.lock.json`, `RestoreLockedMode` in CI, and a `nuget.config` that clears sources and maps all packages to nuget.org. Fixtures under `tests/fixtures` do not inherit repository build settings (they stand in for user projects), so their restore is deliberately not locked; they reference no packages beyond the implicit FSharp.Core. Deviation from plan: no.

## ADR-005 — Plan 02 starts while agent-gates plan 01 is blocked (2026-12-18)
Context: 00 §0 orders the plans 01 → 05 → 02 → 03 → 04. Agent-gates plan 01 M1 is complete but blocked on a human decision (review-round limit reached with a final finding fixed but unconfirmed). Plan 05 needs plan 01 merged; plan 02 needs agent-gates only for its integration milestone M6.
Decision: work on plan 02 M0–M5 in this separate repository meanwhile; M6 waits for agent-gates plan 05. Consequences: no code dependency on agent-gates until M6. Deviation from plan: yes (00 §0 build order).

## ADR-004 — Configuration through fcc.json (2026-12-18)
Context (spike T0.2): FSharp.Analyzers.SDK 0.43.1 passes no analyzer configuration to analyzers: `CliContext`/`EditorContext` carry file, parse/check results, project options and ignore ranges only; no `.editorconfig` or property bag. The CLI offers only severity overrides (`--treat-as-info|hint|warning|error`, with `*` wildcards) and include/exclude of analyzers and files.
Decision: use the plan's fallback — `fcc.json`, found by walking up from the analyzed file's directory and stopping at the first directory containing `.git`; cached by path + last-write time; strict, max 64 KB; invalid → defaults + one info diagnostic (plan §7). Severity changes go through the CLI's `--treat-as-*` options. Deviation from plan: no (the plan's named fallback).

## ADR-003 — Package layout (2026-12-18)
Context (spike T0.2): the SDK loads every assembly whose name contains "Analyzer" from `--analyzers-path` (searched recursively) and resolves its dependencies from the same folder. The convention for analyzer packages is `analyzers/dotnet/fs/` (used by G-Research.FSharp.Analyzers 0.28.0, whose package has only that folder), consumed with `<PackageReference … PrivateAssets="all" IncludeAssets="analyzers" />` and `--analyzers-path $(PkgX_Y)/analyzers/dotnet/fs`, or through `FSharp.Analyzers.Build` (`AnalyzeFSharpProject` target). Ionide (FsAutoComplete) loads from the paths in `FSharp.analyzersPath` and requires the same SDK version.
Decision: `FSharp.CognitiveComplexity.Analyzers.nupkg` contains `analyzers/dotnet/fs/FSharp.CognitiveComplexity.Analyzers.dll` and `FSharp.CognitiveComplexity.dll` only: `IncludeBuildOutput=false`, `SuppressDependenciesWhenPacking=true`, `DevelopmentDependency=true`. The host provides FSharp.Analyzers.SDK, FCS and FSharp.Core, so they are not packed. The integration test asserts this layout. Deviation from plan: no.

## ADR-002 — Version pins (2026-12-18)
Context (spike T0.2): FSharp.Analyzers.SDK 0.43.1 (latest) targets net10.0 only and depends on FSharp.Compiler.Service `[43.13.404]` and FSharp.Core `[10.1.404]` exactly; the `fsharp-analyzers` CLI tool is versioned with the SDK (0.43.1). Expecto 10.2.3 with YoloDev.Expecto.TestSdk 0.16.1 (see agent-gates ADR-003).
Decision: pin FSharp.Analyzers.SDK 0.43.1, `fsharp-analyzers` 0.43.1 (tool manifest), FCS 43.13.404, FSharp.Core 10.1.404 (implicit reference disabled). These move together. Deviation from plan: no.

## ADR-001 — Everything targets net10.0 (2026-12-18)
Context: 00 §2 says libraries target net8.0 unless a plan says otherwise. The analyzer host (SDK 0.43.1, CLI, current FsAutoComplete) is net10.0-only, and the pure library `FSharp.CognitiveComplexity` must load into it with the same FCS.
Decision: the library, the analyzers and the tests target net10.0. Analyzer API (spike): `[<CliAnalyzer(name, shortDescription, helpUri)>]` on `Analyzer<CliContext>` and `[<EditorAnalyzer(...)>]` on `Analyzer<EditorContext>`, where `Analyzer<'T> = 'T -> Async<Message list>` and `Message = { Type; Message; Code; Severity; Range; Fixes }`; `EditorContext.CheckFileResults` is optional, the parse tree is always present (our analyzers use only `ParseFileResults.ParseTree`). CLI: `fsharp-analyzers --project <fsproj> --analyzers-path <dir> --report <sarif>`; the project must be restored. Deviation from plan: yes (00 §2 library target).
