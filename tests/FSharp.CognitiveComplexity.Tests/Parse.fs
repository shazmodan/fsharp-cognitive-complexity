/// Parses F# source text into an untyped tree for tests.
module FSharp.CognitiveComplexity.Tests.Parse

open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text

let private checker = lazy (FSharpChecker.Create())

/// Parses `source` as the implementation file `Test.fs`.
let parse (source: string) =
    let file = "Test.fs"

    let options =
        { FSharpParsingOptions.Default with
            SourceFiles = [| file |]
        }

    let result =
        checker.Value.ParseFile(file, SourceText.ofString source, options)
        |> Async.RunSynchronously

    if result.ParseHadErrors then
        failwithf "parse errors: %A" result.Diagnostics

    result.ParseTree
