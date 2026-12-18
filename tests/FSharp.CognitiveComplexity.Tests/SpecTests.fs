/// Executable specification: every F# block in docs/spec.md preceded by `<!-- expect: … -->`.
module FSharp.CognitiveComplexity.Tests.SpecTests

open System.IO
open System.Text.RegularExpressions
open Expecto
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Tests.Parse

type Example =
    {
        Line: int
        Expected: int
        Unit: string option
        Source: string
    }

let private knownKeys = set [ "FCC001"; "unit" ]

let private examplePattern =
    Regex(
        @"^<!-- expect: (?<keys>[^\n]*?) -->\n```fsharp\n(?<code>.*?)\n```",
        RegexOptions.Multiline ||| RegexOptions.Singleline,
        System.TimeSpan.FromSeconds 5.0
    )

/// Parses the examples of a spec document (line endings normalized to LF).
let parseExamples (text: string) =
    let text = text.Replace("\r\n", "\n")

    [
        for m in examplePattern.Matches text ->
            let line = text.Substring(0, m.Index).Split('\n').Length

            let keys =
                m.Groups["keys"].Value.Split(' ', System.StringSplitOptions.RemoveEmptyEntries)
                |> Array.map (fun kv ->
                    match kv.Split('=', 2) with
                    | [| k; v |] when knownKeys.Contains k -> k, v
                    | _ -> failwithf "docs/spec.md line %d: unknown expect key '%s'" line kv)
                |> Map.ofArray

            match Map.tryFind "FCC001" keys with
            | None -> failwithf "docs/spec.md line %d: FCC001 is required" line
            | Some v ->
                {
                    Line = line
                    Expected = int v
                    Unit = Map.tryFind "unit" keys
                    Source = m.Groups["code"].Value
                }
    ]

let private specText =
    lazy (File.ReadAllText(Path.Combine(Repo.root.Value, "docs", "spec.md")))

let private scoreOf (example: Example) =
    // A module header makes the block a valid library file; it is not part of any unit.
    let units = Units.units (parse ("module Spec\n\n" + example.Source))

    let unit =
        match example.Unit, units with
        | Some name, _ ->
            match units |> List.filter (fun u -> u.Name = name) with
            | [ u ] -> u
            | other -> failtestf "expected one unit named %s, found %d" name other.Length
        | None, [ u ] -> u
        | None, other -> failtestf "expected exactly one unit, found %A" (other |> List.map (fun u -> u.Name))

    Complexity.scoreUnit unit

[<Tests>]
let tests =
    let examples = parseExamples specText.Value

    testList
        "Spec"
        [
            testCase "docs/spec.md has at least 40 examples"
            <| fun () -> Expect.isGreaterThanOrEqual examples.Length 40 "examples"

            testCase "an example with an unknown key is rejected"
            <| fun () ->
                Expect.throws
                    (fun () -> parseExamples "<!-- expect: FCC01=1 -->\n```fsharp\nlet x = 1\n```" |> ignore)
                    "unknown key"

            yield!
                examples
                |> List.map (fun ex ->
                    testCase $"docs/spec.md line {ex.Line}"
                    <| fun () ->
                        let score = scoreOf ex

                        Expect.equal
                            score.Total
                            ex.Expected
                            $"score of\n{ex.Source}\ncontributions: %A{score.Contributions
                                                                       |> List.map (fun c -> c.Construct, c.Increment, c.Range.StartLine)}")
        ]
