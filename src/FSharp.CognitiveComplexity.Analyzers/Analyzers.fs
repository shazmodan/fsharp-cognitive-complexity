/// FSharp.Analyzers.SDK entry points.
module FSharp.CognitiveComplexity.Analyzers.Analyzers

open FSharp.Analyzers.SDK
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity

/// Default FCC001 limit: a unit scoring above it is reported (plan §3).
[<Literal>]
let DefaultFcc001Limit = 15

[<Literal>]
let private Fcc001HelpUri =
    "https://github.com/shazmodan/fsharp-cognitive-complexity/blob/main/docs/rules/FCC001.md"

let private warning code message range =
    {
        Type = "Cognitive complexity"
        Message = message
        Code = code
        Severity = Severity.Warning
        Range = range
        Fixes = []
    }

/// FCC001 messages for units: one per unit above `limit`, at the unit's name, and one per unit that
/// could not be scored completely (an incomplete score never passes).
let fcc001ForUnits (limit: int) (units: Units.CodeUnit list) : Message list =
    units
    |> List.choose (fun u ->
        let score = Complexity.scoreUnit u

        if score.Incomplete then
            Some(warning "FCC001" (Messages.fcc001Incomplete u.Name score limit) u.NameRange)
        elif score.Total > limit then
            Some(warning "FCC001" (Messages.fcc001 u.Name score limit) u.NameRange)
        else
            None)

/// Exceptions an analyzer must not swallow.
let private isFatal (e: exn) =
    match e with
    | :? System.OutOfMemoryException
    | :? System.OperationCanceledException -> true
    | _ -> false

/// Runs `analyze` for a file and never throws (except fatal exceptions and cancellation): a file
/// that cannot be scored gets one FCC001 at its start, so it never passes silently.
let failClosed (fileName: string) (analyze: unit -> Message list) : Message list =
    let fileStart () = Range.mkFirstLineOfFile fileName

    try
        analyze ()
    with
    | :? System.InsufficientExecutionStackException -> [ warning "FCC001" Messages.fcc001FileTooDeep (fileStart ()) ]
    | e when not (isFatal e) -> [ warning "FCC001" (Messages.fcc001Failed (e.GetType().Name)) (fileStart ()) ]

/// FCC001 messages for a parse tree (fail-closed).
let fcc001Messages (limit: int) (input: ParsedInput) : Message list =
    failClosed input.FileName (fun () -> fcc001ForUnits limit (Units.units input))

/// CLI entry point of FCC001.
[<CliAnalyzer("FccCognitiveComplexity", "Cognitive complexity of a unit (FCC001)", Fcc001HelpUri)>]
let fcc001Cli: Analyzer<CliContext> =
    fun ctx -> async { return fcc001Messages DefaultFcc001Limit ctx.ParseFileResults.ParseTree }

/// Editor entry point of FCC001: the same function on the same parse tree.
[<EditorAnalyzer("FccCognitiveComplexity", "Cognitive complexity of a unit (FCC001)", Fcc001HelpUri)>]
let fcc001Editor: Analyzer<EditorContext> =
    fun ctx -> async { return fcc001Messages DefaultFcc001Limit ctx.ParseFileResults.ParseTree }

/// Messages for the M0 "hello" analyzer: one per top-level binding named `todo` (scaffolding,
/// ADR-006).
let helloMessages (input: ParsedInput) : Message list =
    (try
        Units.topLevelBindings input
     with e when not (isFatal e) ->
         [])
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
