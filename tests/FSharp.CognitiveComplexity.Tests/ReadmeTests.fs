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
            testCase "every JSON snippet parses, and every fcc.json snippet is accepted by the configuration parser"
            <| fun () ->
                let json = blocks "json"
                Expect.isNonEmpty json "JSON snippets"

                let configs =
                    json
                    |> List.filter (fun b ->
                        use doc = JsonDocument.Parse b
                        let mutable rules = Unchecked.defaultof<JsonElement>
                        doc.RootElement.TryGetProperty("rules", &rules))

                Expect.isNonEmpty configs "an fcc.json snippet"

                for c in configs do
                    match Config.parse c with
                    | Ok _ -> ()
                    | Error e -> failtestf "README fcc.json rejected: %s\n%s" e c
        ]
