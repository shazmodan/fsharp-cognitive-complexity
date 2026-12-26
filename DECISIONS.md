# Decisions

## ADR-016 — The analyzed files can be in the results (2026-12-26)
Context: the gate runner has to know which files the analyzers saw: a `Compile` item can have a condition that is true for the build and false for the CLI. The CLI names its files only in its text output. A file name or a project can put lines of its own there, and on Windows the output has other characters than the names, so it cannot be trusted.
Decision:
- A CLI analyzer of its own, `FccFiles`, gives one Info `FCC100` for each file, with the full path from the context, unchanged. The SARIF file is JSON, so a path cannot look like a result of its own.
- It is off unless the environment variable `FCC_REPORT_FILES` is `1`. An info for each file would be noise for everybody else, and in `fcc.json` a change could turn it off or on.
- A path with U+FFFD or an unpaired surrogate gets no result: JSON cannot tell it from another path. A comment of the SDK that ignores FCC100 also removes it. In both cases a file is missing that was analyzed, never the other way around.
- The message is a contract with the gate runner, like those of plan §8.
Consequences: the next release is 0.2.0, because this is a new feature.
Deviation from plan: yes (a rule that the plan does not have).

## ADR-015 — The agent gates check every change (2026-12-26)
Context: every .NET repository of the owner uses `dotnet gate` (AgentGates). This one had none.
Decision: `gate.json` with the steps build, format, change-guard, test, diff-coverage and nuget-audit, and a CI job for pull requests. `coverlet.collector` is added to the test projects for the coverage.
There is no step `fsharp-analyzers`: its analyzers are the package of this repository, and NuGet does not let a project refer to a package with its own name (NU1108). The complexity limits are therefore not checked here.
Deviation from plan: no.

## ADR-014 — Releases are published by a workflow that the owner approves (2026-12-22)
Context: the package was only tagged, and the shared workflow (§6.3) says that tags trigger nothing beyond CI and that publishing stays manual. The owner asked for a pipeline on 2026-12-22.
Decision:
- `.github/workflows/publish.yml` runs on `v*` tags: tests on Windows and Linux, the package, the push to nuget.org, a GitHub release. It follows the workflows of fsharp-ballast and DependencyChecker.
- Trusted Publishing instead of an API key. Only the publish job can request the token, and it runs no repository code. The environment `nuget` needs the approval of the owner and accepts only `v*` tags; a tag ruleset lets only administrators create, change or delete such tags.
- The version comes from the tag (MinVer), so there is no version in a project file to compare with. The build job compares the name of the package with the tag, before the owner is asked to approve; the publish job compares again, on the artifact with the ID that the build job reported, because repository code ran in the build job. It also compares the ID and version in the `.nuspec`, which are what nuget.org goes by. It pushes that one file, and a version that exists already fails the run.
- Agents still publish nothing: they push no `v*` tag unless the owner asks for that release, and never approve a run.
- The first release is `v0.1.1`: the commit of `v0.1.0` has no workflow, and a public tag is not moved.
- The README describes the local package source until the first version is on nuget.org.
Deviation from plan: yes (00 §6.3: a tag starts a release here; the rest of the shared file holds).

## ADR-013 — The hello analyzer FCC000 is removed (2026-12-21)
Context: the package still had the M0 scaffolding analyzer, which flags every binding named `todo` (ADR-009, ADR-012, and ADR-006, which commit ae0dc43 took out of this file; see the git history). The owner approved the removal, with its tests, on 2026-12-21.
Decision:
- `helloMessages`, `helloCli`, `helloEditor`, `Units.topLevelBindings`, `Units.NamedBinding` and `HelloTests.fs` are gone, and so is the assertion on the hello analyzer in `Fcc001Tests.fs`. The code FCC000 is not used again.
- The integration test on `tests/fixtures/Hello` stays. It checks the package layout as before, and now expects no diagnostics and a SARIF file that parses. The path and position of a diagnostic in SARIF are checked on the Complexity fixture.
Deviation from plan: the acceptance of M0 ("reports exactly one diagnostic" on Hello) described the scaffolding and holds no longer.

## ADR-012 — Release preparation (2026-12-18)
Context: plan M5.
Decision:
- The README documents installing from a locally packed folder: the package is not published (the shared workflow forbids `dotnet nuget push`), so "install" means `dotnet pack` plus a package source. Its JSON snippets are checked by a unit test (every block parses; every `fcc.json` block is accepted by `Config.parse`) and its `dotnet` commands by an integration test (every flag appears in that command's `--help`; an unknown command fails the test).
- The clean-machine test runs in CI as an integration test: an empty `NUGET_PACKAGES`, a fresh project outside the repository whose `nuget.config` has only the local feed (mapped to this package) and nuget.org, a restore, and the `fsharp-analyzers` CLI on the installed `analyzers/dotnet/fs` folder with `--report` SARIF, expecting exactly one FCC001.
- The README uses `0.1.0`, the version from the `v0.1.0` tag on; it says that `dotnet pack` prints the version to use before then. The flag check matches whole tokens and checks itself against a truncated and an unknown flag; flags in inline code in the README and rule docs are checked against the `fsharp-analyzers` help. Config snippets are fenced `json` (each must pass `Config.parse`), editor settings `jsonc`. The clean-machine test restores with `--configfile` only, under a temp root with empty MSBuild props and a `.git`, and asserts the package came from the local feed.
- Compatibility (T5.2) is a table in the README: 0.1.0 ↔ FSharp.Analyzers.SDK 0.43.1 ↔ `fsharp-analyzers` 0.43.1 ↔ FCS 43.13.404 ↔ .NET 10 (ADR-002).
- T5.3 (tag `v0.1.0`) waits for the owner: the package still contains the FCC000 hello analyzer, whose removal needs the owner's approval (PROGRESS follow-up). Tagging a release that flags every `todo` binding would ship a placeholder. (Superseded by ADR-013: FCC000 is removed.)
Deviation from plan: T5.3 is held, as above.

## ADR-011 — Calibration method and outcome (2026-12-18)
Context: plan M4 (T4.1–T4.4).
Decision:
- `scripts/calibrate.fsx` clones the pinned corpus and runs `scripts/Calibrate`, a console project that does the scoring: `dotnet fsi` cannot load FCS 43.13 (MissingMethod), so the scorer cannot run in the script itself. The project is not in the solution, so CI neither builds nor runs it; the tests never touch the network. Deviation from plan: the scoring lives in a console project driven by the script, not in the script.
- Corpus (SHAs in the script and in `docs/calibration.md`): Fantomas, FsToolkit.ErrorHandling, Giraffe, FsCheck, Argu. Left out: Fantomas's formatter snapshot inputs and demo fixtures (about 5 700 fragment files) and `tests/data` (copies of compiler code, including an older copy of its own CodePrinter), because they are not maintained code of the project. Files are parsed as the last file of an application, with no defines, so script-like `Program.fs` files parse.
- Pairs for T4.2 (revised after review round 1, which found the first, unstratified draw biased toward trivial pairs): 30 seeded pairs, 10 per band of the higher score (5–14, 15–29, 30 and more), both units from maintained non-test code with 5–80 code lines and a score of at least 1, differing by at least 5. The `reviewer` agent judged them in three calls of 10 (code only, random A/B order, no scores or repositories; names stay visible) from files outside the repository; per-pair scores are written to the repository only after judging, and each answer carries a hash of its pair's code so changed pairs cannot inherit old answers (`docs/calibration-judgements.txt`). The discarded first draw had 83 % agreement.
- Outcome: agreement 27 of 30 (90 %; per band 100 %, 80 %, 90 %), above the 70 % threshold, so no spec change (T4.3 not needed). Limits are stated in `docs/calibration.md` (one AI judge, visible names, wide pairs, ±15 points).
- T4.4: measured over all units, as the plan says, the old default 15 flagged 1.7 % — far below "roughly the top 5–10 %" — so the default is lowered to **6**, which flags 5.4 % (the most conservative limit inside the band; 7 would flag 4.8 %). Over units with any control flow, 6 flags about 19 %. This is much stricter than the limit of 15 used by other cognitive complexity tools; owners who prefer that set `"FCC001": { "limit": 15 }` in `fcc.json`. The 5–10 % criterion is met on the corpus as defined above; including the left-out directories, limit 6 flags 4.4 % (limit 5 would flag 5.2 %), which is still "roughly" the band. The FCC001 fixture and the tests that depend on the default (f14/f15/f16 → f5/f6/f7) change with it; they are equally strict. A first draft of this ADR kept 15 by counting only units with control flow; review round 1 rejected that as redefining the criterion after the fact. FCC002–FCC004 defaults flag 0.7 %, 0.3 % and 3.4 % of all units; the plan sets no target for them and they stay.
Deviation from plan: the console project above; stratified, filtered sampling instead of plain "30 random pairs" (to avoid trivial pairs, review round 1); and three batched judgement calls instead of one call per pair.

## ADR-010 — FCC002–FCC004, configuration and one analyzer (2026-12-18)
Context: M3 adds three rules and `fcc.json` configuration (ADR-004); plan §5 leaves some counting details open.
Decision:
- One analyzer (`FccAnalyzers`: `fccCli`/`fccEditor`) computes all enabled rules from one unit discovery and reports a rejected configuration once per file. It replaces the M2 `fcc001Cli`/`fcc001Editor` entry points; the editor-equals-CLI test now calls the new ones.
- FCC002 counts `match`/`match!`/`function` nested in case bodies and `when` guards of other matches (lambdas in between count); a match in another match's scrutinee is not nested. The diagnostic points at the first deepest match keyword. Walked iteratively.
- FCC003 counts every curried group and tuple element (nested tuples flattened), `()` counts 0, named arguments count one each; a property counts its accessor with the most parameters; a lambda that is a value's body declares no parameters.
- FCC004 counts the lines from the unit's first line (its head) to its last that hold code. Which lines hold code comes from one pass of FCS's stable line tokenizer (`FSharpSourceTokenizer`) over the file: a line holds code when it starts inside a string literal or has a token that is not whitespace or a comment (`//`, `///`, `(* *)`, also inside interpolation holes). This replaced a first version built on comment trivia and expression-level string ranges (review M3: missed strings outside bodies, comments in holes, and was quadratic on hostile input); the tokenizer pass is linear in the file size. The experimental `FSharpLexer` API was not used (it would need a FS0057 suppression). The tokenizer knows no defines: lines of an inactive `#if` branch count when not blank or a directive (the project may define the symbol); `#else`/`#endif` lines are not code, `#if X` lines are. The pass runs only when FCC004 is enabled. `CodeUnit.Range` is the binding with its body (`RangeOfBindingWithRhs`).
- `fcc.json`: `{ "rules": { "FCC00n": { "enabled": bool, "limit": 0..100000 } } }`, every key optional (0 allows, for example, "no parameters"); unknown keys, duplicate keys, wrong types, negative, non-integer or out-of-range limits, comments, trailing commas and nesting deeper than 8 are errors; at most 64 KB (read with a bounded buffer); any other parse or read exception is a rejection too. Only a non-empty regular file that is not a link is opened (a FIFO or device has size 0, so it is never opened and cannot block; links could point outside the repository). The file is the nearest one walking up from the analyzed file's directory to the first directory containing `.git`; outside a git repository, and for UNC paths, no configuration is read (security review M3: a parent or temp directory could hold a planted file). A linked directory on the way up also ends the search (security review M3, round 2). Accepted limits: a mapped network drive is not recognised as remote (the git-root requirement bounds it), and a file swapped between the checks and the open is still opened (only a local attacker can race it, and the read is bounded and fails closed). Results are cached by path, last-write time and length, at most 1 000 entries (cleared when full); rejection reasons are truncated to 200 characters.
- Trust boundary: a repository's own `fcc.json` can raise limits or disable rules, so a pull request can loosen its own gate. The gate runner (agent-gates plan 05) should take configuration from the base branch or treat changes to `fcc.json` as needing review (follow-up recorded there). A rejected file gives defaults plus one Info diagnostic `FCC099` at the start of each analyzed file, with the path and reason sanitized like names. Severity overrides stay with the SDK CLI (`--treat-as-*`).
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
- `fcc001Messages` never throws except fatal exceptions and cancellation (`failClosed`, tested directly): any other exception becomes one FCC001 at the start of the file naming the exception type. The hello analyzer returns nothing on any non-fatal exception (superseded by ADR-013: it is removed).
- The editor-equals-CLI test feeds both entry points one shared FCS parse and check of the fixture as a script; the real CLI's context building is covered by the integration test.
- The limit is the constant 15 until configuration arrives in M3 (superseded: configurable since M3, default 6 since ADR-011).
- The FCC000 hello analyzer stays registered for now: removing it means deleting its tests, which needs the owner's approval (recorded in PROGRESS.md for before release). (Superseded by ADR-013: it is removed.)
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
