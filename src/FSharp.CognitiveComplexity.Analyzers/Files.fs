/// Names the analyzed files in the results, for a tool that has to know that none is missing (ADR-016).
module FSharp.CognitiveComplexity.Analyzers.Files

open System

/// The environment variable that asks for it. It is no setting of `fcc.json`, which a change can edit.
[<Literal>]
let Variable = "FCC_REPORT_FILES"

/// Whether a value of the variable asks for the files.
let isAskedFor (value: string) =
    String.Equals(value, "1", StringComparison.Ordinal)

/// Whether JSON can hold a path as it is. An unpaired surrogate becomes U+FFFD there, which can be in the name of
/// another file.
let isExact (path: string) =
    let rec look i =
        if i >= path.Length then
            true
        elif path[i] = '\uFFFD' then
            false
        elif not (Char.IsSurrogate path[i]) then
            look (i + 1)
        else
            i + 1 < path.Length
            && Char.IsSurrogatePair(path[i], path[i + 1])
            && look (i + 2)

    look 0
