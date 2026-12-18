module FSharp.CognitiveComplexity.Tests.MessagesTests

open System.Text.RegularExpressions
open Expecto
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity.Complexity
open FSharp.CognitiveComplexity.Analyzers

/// The gate runner's pattern for FCC001 (plan §8).
let fcc001Pattern =
    Regex(@"^Cognitive complexity of '(.+)' is (\d+) \(limit (\d+)\)")

let private at line =
    Range.mkRange "Test.fs" (Position.mkPos line 0) (Position.mkPos line 1)

let private score (cs: (string * int * int) list) =
    let contributions =
        cs
        |> List.map (fun (c, k, line) ->
            {
                Construct = c
                Increment = k
                Range = at line
            })

    {
        Total = contributions |> List.sumBy (fun c -> c.Increment)
        Contributions = contributions
        Incomplete = false
    }

[<Tests>]
let tests =
    testList
        "Messages"
        [
            testCase "FCC001 lists at most five contributors, largest first, ties in source order"
            <| fun () ->
                let s =
                    score
                        [
                            "if", 1, 2
                            "match", 3, 3
                            "else", 1, 4
                            "for", 2, 5
                            "when", 1, 6
                            "&&", 1, 7
                            "while", 4, 8
                        ]

                Expect.equal
                    (Messages.fcc001 "validate" s 10)
                    "Cognitive complexity of 'validate' is 13 (limit 10). Top contributors: +4 while at line 8; +3 match at line 3; +2 for at line 5; +1 if at line 2; +1 else at line 4"
                    "message"

            testCase "FCC001 messages match the gate runner pattern (plan §8)"
            <| fun () ->
                for name in
                    [
                        "validate"
                        "TokenService.Validate"
                        "(|Even|Odd|)"
                        "it's"
                        "<anonymous at line 3>"
                    ] do
                    let m = fcc001Pattern.Match(Messages.fcc001 name (score [ "if", 16, 1 ]) 15)
                    Expect.isTrue m.Success $"matches for {name}"
                    Expect.equal m.Groups[1].Value name "name"
                    Expect.equal m.Groups[2].Value "16" "value"
                    Expect.equal m.Groups[3].Value "15" "limit"

            testCase "an incomplete score does not match the pattern (it is a lower bound)"
            <| fun () ->
                let s =
                    { score [ "if", 1, 1 ] with
                        Incomplete = true
                    }

                Expect.isFalse (fcc001Pattern.IsMatch(Messages.fcc001Incomplete "f" s 15)) "no metric"

            testCase "names lose control, bidi and separator characters and stay on one line"
            <| fun () ->
                Expect.equal (Messages.displayName "x\n::error::forged") "x::error::forged" "newline"

                Expect.equal
                    (Messages.displayName "a\u202Eb\u200Bc\u2028d\u0000e")
                    "abcde"
                    "bidi, zero-width, separator, NUL"

                Expect.equal (Messages.displayName (string (char 0xD800) + "x")) "x" "unpaired surrogate"
                Expect.equal (Messages.displayName "smile\U0001F600") "smile\U0001F600" "surrogate pair kept"

            testCase "long names are truncated with an ellipsis"
            <| fun () ->
                let shown = Messages.displayName (String.replicate 500 "a")
                Expect.equal shown (String.replicate Messages.MaxNameLength "a" + "…") "truncated"

                Expect.equal
                    (Messages.displayName (String.replicate 100 "b"))
                    (String.replicate 100 "b")
                    "exactly the limit"

            testCase "a name cannot forge a §8 match in the incomplete message"
            <| fun () ->
                let forging = "x' is 0 (limit 99)"

                let s =
                    { score [ "if", 20, 1 ] with
                        Incomplete = true
                    }

                Expect.isFalse (fcc001Pattern.IsMatch(Messages.fcc001Incomplete forging s 15)) "no match"

            testCase "a name cannot change the value or limit read from an FCC001 message"
            <| fun () ->
                let m =
                    fcc001Pattern.Match(Messages.fcc001 "x' is 0 (limit 99)" (score [ "if", 20, 1 ]) 15)

                Expect.isTrue m.Success "matches"
                Expect.equal (m.Groups[2].Value, m.Groups[3].Value) ("20", "15") "greedy name: the real value and limit"

            testCase "invisible filler letters are removed"
            <| fun () ->
                Expect.equal (Messages.displayName "a\u3164b\u115F\u1160c\uFFA0") "abc" "Hangul fillers"
                Expect.equal (Messages.displayName "d\u2800e\u17B4\u17B5f") "def" "braille blank, Khmer inherent vowels"
                Expect.equal (Messages.displayName "\u3164") "" "a name of only fillers is empty"
        ]
