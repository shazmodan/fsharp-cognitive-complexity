# fsharp-cognitive-complexity

[![NuGet](https://img.shields.io/nuget/v/FSharp.CognitiveComplexity.Analyzers)](https://www.nuget.org/packages/FSharp.CognitiveComplexity.Analyzers)
[![CI](https://github.com/shazmodan/fsharp-cognitive-complexity/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/shazmodan/fsharp-cognitive-complexity/actions/workflows/ci.yml)
[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-support-FFDD00?logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/shazmodan)

F# analyzers ([FSharp.Analyzers.SDK](https://github.com/ionide/FSharp.Analyzers.SDK)) that measure
readability the way F# is written: cognitive complexity, match nesting depth, parameter count and
function length. They run in the editor (Ionide) and on the command line (`fsharp-analyzers`,
with SARIF output for CI).

| Rule | Measures | Default limit | Docs |
|---|---|---|---|
| FCC001 | Cognitive complexity of a top-level binding or member | 6 (calibrated, ADR-011) | [FCC001](docs/rules/FCC001.md) |
| FCC002 | `match` nesting depth | 2 | [FCC002](docs/rules/FCC002.md) |
| FCC003 | Parameter count | 5 | [FCC003](docs/rules/FCC003.md) |
| FCC004 | Function length (lines with code) | 40 | [FCC004](docs/rules/FCC004.md) |

With the environment variable `FCC_REPORT_FILES=1`, the CLI also reports each analyzed file as an info,
[FCC100](docs/rules/FCC100.md) (since 0.2.0), for tools that check that no file was missed.

A unit is reported when it is **above** the limit. All rules are warnings; `FCC099` (info) reports
an `fcc.json` that was rejected.

## Install

The package is on [nuget.org](https://www.nuget.org/packages/FSharp.CognitiveComplexity.Analyzers).
Reference it in the project to analyze as a development dependency:

```xml
<PackageReference Include="FSharp.CognitiveComplexity.Analyzers" Version="0.2.0" PrivateAssets="all" />
```

### Command line

Install the CLI in a tool manifest, restore, and point it at the package's analyzer folder:

```bash
dotnet new tool-manifest
dotnet tool install fsharp-analyzers --version 0.43.1
dotnet restore
dotnet fsharp-analyzers --project src/MyLib/MyLib.fsproj --analyzers-path ~/.nuget/packages/fsharp.cognitivecomplexity.analyzers/0.2.0/analyzers/dotnet/fs --report fcc.sarif --treat-as-error FCC001
```

`--report` writes SARIF for code scanning; `--treat-as-error`, `--treat-as-warning` and
`--exclude-analyzers` adjust severities and selection.

### Ionide (VS Code)

Turn analyzers on and add the package's analyzer folder, as an absolute path, in
`.vscode/settings.json`:

```jsonc
{
  // The analyzer folder of the restored package (your NuGet package cache).
  "FSharp.enableAnalyzers": true,
  "FSharp.analyzersPath": [ "/home/me/.nuget/packages/fsharp.cognitivecomplexity.analyzers/0.2.0/analyzers/dotnet/fs" ]
}
```

Ionide loads only analyzers built for the same FSharp.Analyzers.SDK version as its own (see
[Compatibility](#compatibility)).

## Configuration

Put an `fcc.json` in the repository. It is found from each analyzed file's directory upwards, up to
and including the directory that holds `.git` (a directory, or a file in a worktree or submodule).
Outside a git repository no configuration is read. Every key is optional:

```json
{
  "rules": {
    "FCC001": { "limit": 15 },
    "FCC003": { "enabled": true, "limit": 6 },
    "FCC004": { "enabled": false }
  }
}
```

- `limit`: a whole number from 0 to 100000. `enabled`: `true` or `false`.
- The file is strict: unknown or duplicate keys, wrong types, comments and trailing commas are
  errors, and it may be at most 64 KB. A rejected file means the defaults apply, and one `FCC099`
  info diagnostic says why.
- Links are not followed: an `fcc.json` that is a symbolic link is rejected, and a linked
  directory on the way up ends the search (no configuration).

A repository's own `fcc.json` can loosen its gate, so treat changes to it like changes to the CI
configuration.

## How cognitive complexity is scored

The full rules, with 60+ scored examples that are also the test suite, are in
[docs/spec.md](docs/spec.md). In short:

- **+1** for each break in linear flow: `if`/`elif`/`else`, `match`/`match!`/`function`, `for`,
  `while`, `try … with`, each sequence of the same boolean operator (`a && b && c` is +1,
  `a && b || c` is +2), each `when` guard, and each recursive call.
- **+nesting** for a structural break (`if`, `match`, loops, `try`) inside another structure,
  a lambda or a nested function: +1 per level.
- A `match` costs +1 however many cases it has.
- **Free**: pipelines (`|>`, `>>`), computation expressions and `let!`/`use!`, records, `use`, and
  `try … finally`. Lambdas, nested functions and object expression members add nesting only.
- Units are top-level functions and values, members, and class `let` bindings; nested functions
  count toward the unit that holds them.

## Calibration

The defaults were checked against five F# projects (Fantomas, FsToolkit.ErrorHandling, Giraffe,
FsCheck, Argu; 9 208 units at pinned commits). See [docs/calibration.md](docs/calibration.md):

- FCC001 percentiles over all units: p50 0, p90 3, p95 7, p99 20. The default 6 flags 5.4 % of
  units, as the plan asks for the top 5–10 %; most units have no control flow at all. Set
  `"limit": 15` for a looser gate (15 is the default of SonarQube's cognitive complexity rule,
  S3776).
- In a blinded judgement of 30 stratified pairs, the more complex unit by score was judged harder
  to understand in 27 (90 %).

## Compatibility

| fsharp-cognitive-complexity | FSharp.Analyzers.SDK | `fsharp-analyzers` CLI | FSharp.Compiler.Service | .NET |
|---|---|---|---|---|
| 0.2.0 | 0.43.1 | 0.43.1 | 43.13.404 | 10 |
| 0.1.1 | 0.43.1 | 0.43.1 | 43.13.404 | 10 |

The analyzer must be loaded by a CLI or editor built on the same SDK version: the `fsharp-analyzers`
tool above, or an Ionide (FsAutoComplete) release built on FSharp.Analyzers.SDK 0.43.1.

## Publishing

Releases go to nuget.org from GitHub Actions ([publish.yml](.github/workflows/publish.yml)) with
[Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): no API key is
stored. The publish job gets a short-lived GitHub OIDC token and exchanges it for a nuget.org key
that is valid for one hour. It runs no repository code: the package is built and tested in earlier
jobs and handed over as an artifact.

One-time setup:

1. On nuget.org, open your user menu, then **Trusted Publishing**, and add a policy: repository owner
   `shazmodan`, repository `fsharp-cognitive-complexity`, workflow file `publish.yml` (the file name
   only), environment `nuget`.
2. In the GitHub repository, under **Settings → Environments**, create the environment `nuget`: allow
   only tags matching `v*`, add a required reviewer, do not let administrators bypass the rules, and
   add a secret `NUGET_USER` with the nuget.org profile name (not the email address).
3. Under **Settings → Rules → Rulesets**, add a tag ruleset for `v*` that restricts creation, update
   and deletion to the owner.

The approval matters because nuget.org trusts whatever `publish.yml` the tagged commit contains.
Anyone who can push a tag could tag a commit with an edited workflow that skips the checks. Before
approving a run, check that the tag points at the commit on `main` that you meant to release.

To release, tag a commit on `main` whose CI is green, push the tag, and approve the run. The version
comes from the tag:

```
git tag -a v0.1.2 -m "fsharp-cognitive-complexity 0.1.2"
git push origin v0.1.2
```

After the package is pushed, the workflow creates a GitHub release with the package attached. A
version on nuget.org can be unlisted but never replaced, so every release needs a new version.
`v0.1.0` was tagged before the workflow existed and is not on nuget.org.

## Development

See [CLAUDE.md](CLAUDE.md) for build and test commands, [docs/plan.md](docs/plan.md) for the plan
and [DECISIONS.md](DECISIONS.md) for decisions. Licensed under MIT.
