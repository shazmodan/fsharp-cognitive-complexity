module FSharp.CognitiveComplexity.Tests.ReadmeTests

open System.IO
open System.Text.Json
open System.Text.RegularExpressions
open Expecto
open FSharp.CognitiveComplexity.Analyzers

/// The fenced code blocks of README.md with the given info string.
let blocks (language: string) =
    let text =
        File.ReadAllText(Path.Combine(Repo.root.Value, "README.md")).Replace("\r\n", "\n")

    Regex.Matches(text, $"```{language}\n(.*?)\n```", RegexOptions.Singleline)
    |> Seq.map (fun m -> m.Groups[1].Value)
    |> List.ofSeq

[<Tests>]
let tests =
    testList
        "README"
        [
            testCase "every json block is a valid fcc.json; jsonc blocks (editor settings) parse"
            <| fun () ->
                let configs = blocks "json"
                Expect.isNonEmpty configs "fcc.json snippets"

                for c in configs do
                    match Config.parse c with
                    | Ok _ -> ()
                    | Error e -> failtestf "README fcc.json rejected: %s\n%s" e c

                let settings = blocks "jsonc"
                Expect.isNonEmpty settings "editor settings snippets"

                for b in settings do
                    use _ =
                        JsonDocument.Parse(b, JsonDocumentOptions(CommentHandling = JsonCommentHandling.Skip))

                    ()
        ]
