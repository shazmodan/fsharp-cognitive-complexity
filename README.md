# fsharp-cognitive-complexity

F# analyzers (FSharp.Analyzers.SDK) that measure readability the way F# is written: cognitive
complexity, match nesting depth, parameter count and function length.

| Rule | Measures | Default limit |
|---|---|---|
| FCC001 | Cognitive complexity of a top-level binding or member | 6 (calibrated, ADR-011) |
| FCC002 | `match` nesting depth | 2 |
| FCC003 | Parameter count | 5 |
| FCC004 | Function length (non-blank, non-comment lines) | 40 |

Status: in development. See `docs/plan.md`. Licensed under MIT.
