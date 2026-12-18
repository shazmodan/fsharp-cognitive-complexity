/// FSharp.Analyzers.SDK entry points.
module FSharp.CognitiveComplexity.Analyzers.Analyzers

open FSharp.Analyzers.SDK
open FSharp.CognitiveComplexity

/// Messages for the M0 "hello" analyzer: one per top-level binding named `todo`.
let helloMessages (input: FSharp.Compiler.Syntax.ParsedInput) : Message list =
    Units.topLevelBindings input
    |> List.filter (fun b -> b.Name = "todo")
    |> List.map (fun b ->
        {
            Type = "FCC000 hello"
            Message = "Binding named 'todo'"
            Code = "FCC000"
            Severity = Severity.Warning
            Range = b.NameRange
            Fixes = []
        })

/// CLI entry point of the hello analyzer.
[<CliAnalyzer("FccHelloAnalyzer", "Flags bindings named todo (scaffolding check)")>]
let helloCli: Analyzer<CliContext> =
    fun ctx -> async { return helloMessages ctx.ParseFileResults.ParseTree }

/// Editor entry point of the hello analyzer.
[<EditorAnalyzer("FccHelloAnalyzer", "Flags bindings named todo (scaffolding check)")>]
let helloEditor: Analyzer<EditorContext> =
    fun ctx -> async { return helloMessages ctx.ParseFileResults.ParseTree }
