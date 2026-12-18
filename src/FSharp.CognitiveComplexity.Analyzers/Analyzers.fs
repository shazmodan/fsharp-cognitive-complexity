/// FSharp.Analyzers.SDK entry points.
module FSharp.CognitiveComplexity.Analyzers.Analyzers

open FSharp.Analyzers.SDK
open FSharp.Compiler.Syntax
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity

/// Default FCC001 limit: a unit scoring above it is reported (ADR-011; defined once, in Config).
let DefaultFcc001Limit = Config.defaults.Fcc001.Limit

[<Literal>]
let private RulesHelpUri =
    "https://github.com/shazmodan/fsharp-cognitive-complexity/tree/main/docs/rules"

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

let private atName code message (u: Units.CodeUnit) = warning code message u.NameRange

/// FCC002–FCC004 messages for one unit.
let ruleMessagesForUnit (config: Config.Config) (isCode: int -> bool) (u: Units.CodeUnit) =
    [
        if config.Fcc002.Enabled then
            match MatchNesting.maxDepth u.Bodies with
            | Some(depth, keyword) when depth > config.Fcc002.Limit ->
                yield warning "FCC002" (Messages.fcc002 u.Name depth config.Fcc002.Limit keyword.StartLine) keyword
            | _ -> ()

        if config.Fcc003.Enabled then
            let count = Metrics.parameterCount u

            if count > config.Fcc003.Limit then
                yield atName "FCC003" (Messages.fcc003 u.Name count config.Fcc003.Limit) u

        if config.Fcc004.Enabled then
            let lines = Metrics.lineCount isCode u

            if lines > config.Fcc004.Limit then
                yield atName "FCC004" (Messages.fcc004 u.Name lines config.Fcc004.Limit) u
    ]

/// All enabled rules for a parse tree (fail-closed), given the lines of its source.
let analyze (config: Config.Config) (sourceLines: string array) (input: ParsedInput) : Message list =
    failClosed input.FileName (fun () ->
        let units = Units.units input
        // Only FCC004 needs the tokenizer pass. The lines and the tree come from the same source
        // text, so a unit's lines are always inside the array.
        let code = lazy (Metrics.codeLines sourceLines)

        let isCode line =
            line >= 1 && line <= code.Value.Length && code.Value[line - 1]

        [
            if config.Fcc001.Enabled then
                yield! fcc001ForUnits config.Fcc001.Limit units
            for u in units do
                yield! ruleMessagesForUnit config isCode u
        ]
        |> List.sortBy (fun m -> m.Range.StartLine, m.Range.StartColumn, m.Code))

/// The info diagnostic for a rejected configuration file, at the start of the analyzed file.
let configMessages (fileName: string) (loaded: Config.Loaded) : Message list =
    match loaded.Path, loaded.Error with
    | Some path, Some reason ->
        [
            {
                Type = "Cognitive complexity configuration"
                Message = Messages.configInvalid path reason
                Code = "FCC099"
                Severity = Severity.Info
                Range = Range.mkFirstLineOfFile fileName
                Fixes = []
            }
        ]
    | _ -> []

let private run (fileName: string) (sourceText: ISourceText) (input: ParsedInput) =
    let loaded =
        try
            Config.load fileName
        with e when not (isFatal e) ->
            {
                Config = Config.defaults
                Path = None
                Error = None
            }

    let lines =
        Array.init (sourceText.GetLineCount()) (fun i -> sourceText.GetLineString i)

    configMessages fileName loaded @ analyze loaded.Config lines input

[<Literal>]
let private Description =
    "Cognitive complexity, match nesting, parameter count and length (FCC001-FCC004)"

/// CLI entry point of all rules.
[<CliAnalyzer("FccAnalyzers", Description, RulesHelpUri)>]
let fccCli: Analyzer<CliContext> =
    fun ctx -> async { return run ctx.FileName ctx.SourceText ctx.ParseFileResults.ParseTree }

/// Editor entry point of all rules: the same function on the same inputs.
[<EditorAnalyzer("FccAnalyzers", Description, RulesHelpUri)>]
let fccEditor: Analyzer<EditorContext> =
    fun ctx -> async { return run ctx.FileName ctx.SourceText ctx.ParseFileResults.ParseTree }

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
