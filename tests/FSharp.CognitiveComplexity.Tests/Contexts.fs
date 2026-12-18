/// Real analyzer contexts for a source file, built from one FCS parse and check of a script.
module FSharp.CognitiveComplexity.Tests.Contexts

open System.IO
open FSharp.Analyzers.SDK
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text

let private checker = lazy (FSharpChecker.Create(keepAssemblyContents = true))

/// The CLI context and the editor context for `source`, checked as a script.
let forSource (source: string) : CliContext * EditorContext =
    let file = Path.Combine(Path.GetTempPath(), "fcc-context.fsx")
    let text = SourceText.ofString source

    let options, _ =
        checker.Value.GetProjectOptionsFromScript(file, text, assumeDotNetFramework = false, useSdkRefs = true)
        |> Async.RunSynchronously

    let parse, answer =
        checker.Value.ParseAndCheckFileInProject(file, 0, text, options)
        |> Async.RunSynchronously

    let check =
        match answer with
        | FSharpCheckFileAnswer.Succeeded r -> r
        | FSharpCheckFileAnswer.Aborted -> failwith "type check aborted"

    let project = checker.Value.ParseAndCheckProject options |> Async.RunSynchronously
    let projectOptions = AnalyzerProjectOptions.BackgroundCompilerOptions options

    let cli: CliContext =
        {
            FileName = file
            SourceText = text
            ParseFileResults = parse
            CheckFileResults = check
            TypedTree = check.ImplementationFile
            CheckProjectResults = project
            ProjectOptions = projectOptions
            AnalyzerIgnoreRanges = Map.empty
        }

    let editor: EditorContext =
        {
            FileName = file
            SourceText = text
            ParseFileResults = parse
            CheckFileResults = Some check
            TypedTree = check.ImplementationFile
            CheckProjectResults = Some project
            ProjectOptions = projectOptions
            AnalyzerIgnoreRanges = Map.empty
        }

    cli, editor
