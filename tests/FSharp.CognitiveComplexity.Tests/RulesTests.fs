module FSharp.CognitiveComplexity.Tests.RulesTests

open System.IO
open System.Text.RegularExpressions
open Expecto
open FSharp.CognitiveComplexity.Analyzers
open FSharp.CognitiveComplexity.Tests.Parse

let private fixture =
    lazy
        (File
            .ReadAllText(Path.Combine(Repo.root.Value, "tests", "fixtures", "Rules", "Library.fs"))
            .Replace("\r\n", "\n"))

let private lineOf (text: string) (prefix: string) =
    (text.Split('\n') |> Array.findIndex (fun l -> l.StartsWith prefix)) + 1

let private analyzeFixture config =
    let text = fixture.Value
    Analyzers.analyze config (text.Split('\n')) (parse text)

/// The gate runner's patterns (plan §8).
let patterns =
    [
        "FCC002", Regex(@"^Match nesting depth in '(.+)' is (\d+)")
        "FCC003", Regex(@"^'(.+)' has (\d+) parameters")
        "FCC004", Regex(@"^'(.+)' is (\d+) lines long")
    ]
    |> Map.ofList

[<Tests>]
let tests =
    testList
        "Rules"
        [
            testCase "each rule: at the limit no diagnostic, at limit + 1 exactly one"
            <| fun () ->
                let text = fixture.Value
                let messages = analyzeFixture Config.defaults

                let summary = messages |> List.map (fun m -> m.Code, m.Range.StartLine) |> List.sort

                let nest3Match = lineOf text "            match z with"

                Expect.equal
                    summary
                    ([
                        "FCC002", nest3Match
                        "FCC003", lineOf text "let params6"
                        "FCC004", lineOf text "let lines41"
                     ]
                     |> List.sort)
                    $"diagnostics: %A{messages |> List.map (fun m -> m.Message)}"

                for m in messages do
                    let matched = patterns[m.Code].Match m.Message
                    Expect.isTrue matched.Success $"§8 pattern for {m.Code}: {m.Message}"

                let byCode code =
                    messages |> List.find (fun m -> m.Code = code)

                Expect.equal
                    (byCode "FCC002").Message
                    $"Match nesting depth in 'nest3' is 3 (limit 2) at line {nest3Match}"
                    "FCC002 text"

                Expect.equal
                    (byCode "FCC003").Message
                    "'params6' has 6 parameters (limit 5); consider grouping them in a record"
                    "FCC003 text"

                Expect.equal (byCode "FCC004").Message "'lines41' is 41 lines long (limit 40)" "FCC004 text"
                Expect.equal (byCode "FCC003").Range.StartColumn 4 "at the name"

            testCase "the at-limit FCC004 fixture has blank and comment-only lines that must not count"
            <| fun () ->
                let text = fixture.Value.Split('\n')
                let first = lineOf fixture.Value "let lines40"
                let last = lineOf fixture.Value "let lines41" - 2
                let block = text[first - 1 .. last - 1]
                Expect.isTrue (block |> Array.exists (fun l -> l.Trim() = "")) "blank lines"
                Expect.isTrue (block |> Array.exists (fun l -> l.Trim().StartsWith "//")) "line comments"
                Expect.isTrue (block |> Array.exists (fun l -> l.Trim().StartsWith "(*")) "block comments"
                Expect.isGreaterThan block.Length 40 "more than 40 physical lines"

            testCase "configuration changes limits and disables rules"
            <| fun () ->
                let config =
                    { Config.defaults with
                        Fcc002 = { Enabled = false; Limit = 2 }
                        Fcc003 = { Enabled = true; Limit = 6 }
                        Fcc004 = { Enabled = true; Limit = 39 }
                    }

                Expect.equal
                    (analyzeFixture config |> List.map (fun m -> m.Code) |> List.sort)
                    [ "FCC004"; "FCC004" ]
                    "FCC002 off, FCC003 at 6 passes, FCC004 at 39 flags both"

            testCase "names cannot change the value read by the §8 patterns"
            <| fun () ->
                let forged = Messages.fcc002 "x' is 0 (limit 99) at line 1" 3 2 7
                Expect.equal (patterns["FCC002"].Match(forged).Groups[2].Value) "3" "FCC002"
                let forged = Messages.fcc003 "x' has 0 parameters" 7 5
                Expect.equal (patterns["FCC003"].Match(forged).Groups[2].Value) "7" "FCC003"
                let forged = Messages.fcc004 "x' is 0 lines long" 50 40
                Expect.equal (patterns["FCC004"].Match(forged).Groups[2].Value) "50" "FCC004"
        ]
