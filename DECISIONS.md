# Decisions

## ADR-008 — Scoring interpretations and unit details (2026-12-18)
Context: M1 implements plan §4 and §3 exactly; a few points the plan leaves open had to be decided. They are listed in docs/spec.md ("Interpretation notes") with an example each.
Decision:
- Chain links: an `else` branch that is directly an `if` is a link when it is `elif` or its `if` is on the `else` line; an `if` on its own line under `else` is nested.
- Boolean sequences are counted over a maximal `&&`/`||` expression, looking through parentheses; `not (…)` operands start a new expression.
- Recursion counts every reference to a name of the `let rec` group inside the group's bodies (calls and function values); a non-recursive local binding of the same name shadows it.
- A lambda that is the whole body of a unit declares its parameters and does not nest (`let h = fun next ctx -> …` scores like `let h next ctx = …`), so handler values are not penalized. Curried lambdas nest once.
- `when` guards are scored at the nesting level of the case body; conditions and match scrutinees at the current level. Loops inside list/array/sequence expressions count as loops.
- Units also include `let` bindings in classes (functions and values) and members of records, unions and exceptions; class `do` bindings and module-level `do` are not units. A property's getter and setter are one unit (`Bodies` holds both); `CodeUnit` keeps `Bindings` so FCC003/FCC004 (M3) can be computed from them, instead of the `Params`/`Lines` fields sketched in plan §6.
Deviation from plan: no (clarifications of §3/§4); the `CodeUnit` shape differs from the §6 sketch.

## ADR-006 — The hello analyzer covers module-level let bindings only (2026-12-18)
Context: T0.3 says the hello analyzer flags "any binding named `todo`". Its purpose is to prove packaging and CLI loading; the plan's unit of measurement (§5) is the top-level binding or member, and M1 replaces this walker with the real unit extraction, and M2 replaces FCC000 with FCC001.
Decision: FCC000 flags `todo` bindings declared by module-level `let` (including nested modules and `let rec … and`), by simple name. Local lets, members and pattern bindings such as `let (todo, x)` are not flagged; a unit test pins this. Deviation from plan: yes (T0.3 wording narrowed for a throwaway scaffolding analyzer).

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
