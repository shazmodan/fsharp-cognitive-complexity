module FSharp.CognitiveComplexity.Tests.ComplexityTests

open System.Diagnostics
open Expecto
open FsCheck
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Tests.Parse

/// Scores the single unit `f` of a source file.
let scoreOf (source: string) =
    Units.units (parse source)
    |> List.find (fun u -> u.Name = "f")
    |> Complexity.scoreUnit

let private chain (elifs: int) (elseIf: bool) =
    let links =
        [
            for i in 1..elifs ->
                if elseIf then
                    $" else if x = {i} then {i}"
                else
                    $" elif x = {i} then {i}"
        ]
        |> String.concat ""

    $"if x = 0 then 0{links} else -1"

// ---- Generators: small single-line expressions built from source templates ----

let private genCond =
    Gen.elements [ "a"; "b"; "(a && b)"; "(a || b && c)"; "(not (a && b))"; "(x > 1)" ]

let rec private genExpr (depth: int) : Gen<string> =
    if depth = 0 then
        Gen.elements [ "x"; "1"; "(f x)"; "y" ]
    else
        let sub = genExpr (depth - 1)

        Gen.oneof
            [
                sub
                genCond
                Gen.map3 (fun c a b -> $"(if {c} then {a} else {b})") genCond sub sub
                Gen.map3 (fun c a b -> $"(if {c} then {a} elif {c} then {b} else {a})") genCond sub sub
                Gen.map2 (fun a b -> $"(match x with | 1 -> {a} | _ -> {b})") sub sub
                Gen.map3 (fun c a b -> $"(match x with | n when {c} -> {a} | _ -> {b})") genCond sub sub
                Gen.map (fun a -> $"(List.map (fun v -> {a}) xs)") sub
                Gen.map2 (fun a b -> $"(try {a} with _ -> {b})") sub sub
                Gen.map (fun a -> $"(for i in xs do ignore {a})") sub
                Gen.map3 (fun c a b -> $"(if {c} then {a} else if {c} then {b} else {a})") genCond sub sub
                Gen.map2 (fun c a -> $"(while {c} do ignore {a})") genCond sub
                Gen.map2 (fun a b -> $"(task {{ match! x with | 1 -> return {a} | _ -> return {b} }})") sub sub
                Gen.map (fun a -> $"(task {{ let! v = x in return {a} }})") sub
                Gen.map (fun a -> $"(List.map2 (fun v w -> {a}) xs ys)") sub
                Gen.map (fun a -> $"({{ new System.Object() with member _.ToString() = string {a} }})") sub
            ]

let private genBody = Gen.sized (fun s -> genExpr (min 4 (1 + s / 25)))

let private genRootIf =
    Gen.map3 (fun c a b -> $"if {c} then {a} else {b}") genCond genBody genBody

let private genStage =
    Gen.elements
        [
            "|> g"
            "|> List.map (fun v -> v)"
            "|> Seq.filter (fun v -> v > 0)"
            "|> fun v -> v"
            "|> h 1 2"
        ]

let private config =
    { FsCheckConfig.defaultConfig with
        maxTest = 200
    }

[<Tests>]
let tests =
    testList
        "Complexity"
        [
            testCase "if … elif … elif … elif … else scores exactly 5"
            <| fun () ->
                let score = scoreOf $"module M\n\nlet f x = {chain 3 false}\n"
                Expect.equal score.Total 5 "total"

                Expect.equal
                    (score.Contributions |> List.map (fun c -> c.Construct, c.Increment))
                    [ "if", 1; "elif", 1; "elif", 1; "elif", 1; "else", 1 ]
                    "contributions"

            testCase "every link of a long chain costs exactly 1, at any position (elif and else if)"
            <| fun () ->
                for elseIf in [ false; true ] do
                    for k in [ 1; 5; 20 ] do
                        let score = scoreOf $"module M\n\nlet f x = {chain k elseIf}\n"
                        Expect.equal score.Total (k + 2) $"chain of {k} (else if = {elseIf})"

                        Expect.all
                            (score.Contributions |> List.filter (fun c -> c.Construct <> "if"))
                            (fun c -> c.Increment = 1)
                            "links and else never get a nesting penalty"

            testCase "a chain inside a lambda only raises the head of the chain"
            <| fun () ->
                let score =
                    scoreOf $"module M\n\nlet f xs = xs |> List.map (fun x -> {chain 3 false})\n"

                Expect.equal score.Total 6 "if +2, 3 elif, else"

            testCase "contributions record construct, increment and line, in source order"
            <| fun () ->
                let score =
                    scoreOf
                        "module M\n\nlet f a b =\n    match a with\n    | Some x when b ->\n        if x > 0 then 1 else 2\n    | _ -> 0\n"

                Expect.equal
                    (score.Contributions
                     |> List.map (fun c -> c.Construct, c.Increment, c.Range.StartLine))
                    [ "match", 1, 4; "when", 1, 5; "if", 2, 6; "else", 1, 6 ]
                    "contributions"

            testCase "references to outer recursive names are shadowed by a local binding"
            <| fun () ->
                let score = scoreOf "module M\n\nlet rec f x =\n    let f = 1\n    f + x\n"
                Expect.equal score.Total 0 "the inner f is a value"

            testPropertyWithConfig config "adding a pipeline stage never changes the score"
            <| Prop.forAll (Arb.fromGen (Gen.zip genBody genStage)) (fun (body, stage) ->
                let before = scoreOf $"module M\n\nlet f x = {body} |> g\n"
                let after = scoreOf $"module M\n\nlet f x = {body} |> g {stage}\n"
                before.Total = after.Total)

            testPropertyWithConfig config "wrapping a body in task { } never changes the score"
            <| Prop.forAll (Arb.fromGen genBody) (fun body ->
                let before = scoreOf $"module M\n\nlet f x = {body}\n"
                let after = scoreOf $"module M\n\nlet f x = task {{ return {body} }}\n"
                before.Total = after.Total)

            testPropertyWithConfig config "wrapping an if in a lambda increases its contribution by exactly 1"
            <| Prop.forAll (Arb.fromGen genRootIf) (fun body ->
                let before = (scoreOf $"module M\n\nlet f x = {body}\n").Contributions
                let after = (scoreOf $"module M\n\nlet f x = (fun () -> {body}) ()\n").Contributions

                let expected =
                    before
                    |> List.map (fun c ->
                        let bump =
                            if Complexity.structuralConstructs.Contains c.Construct then
                                1
                            else
                                0

                        c.Construct, c.Increment + bump)

                let rootIf = List.head after

                rootIf.Construct = "if"
                && rootIf.Increment = (List.head before).Increment + 1
                && (after |> List.map (fun c -> c.Construct, c.Increment)) = expected)

            testCase "a 2 000-line file with 200 functions is scored within budget"
            <| fun () ->
                let fn i =
                    $"""let f{i} x y xs =
    if x > 0 && y > 0 then
        match x with
        | 1 -> y
        | n when n > 10 -> xs |> List.map (fun v -> if v > 0 then v else -v) |> List.sum
        | _ -> 0
    elif x < 0 then
        try int "1" with _ -> 0
    else
        for i in 1 .. 3 do printfn "%%d" i
        0
"""

                let source = "module Big\n\n" + (List.init 200 fn |> String.concat "\n")
                Expect.isGreaterThanOrEqual (source.Split('\n').Length) 2000 "lines"
                let tree = parse source

                let scoreAll () =
                    Units.units tree |> List.map Complexity.scoreUnit

                scoreAll () |> ignore // warm-up (JIT)
                let sw = Stopwatch.StartNew()
                let scores = scoreAll ()
                sw.Stop()
                Expect.equal scores.Length 200 "units"
                Expect.all scores (fun s -> s.Total = scores.Head.Total) "same score for each copy"
                Expect.isLessThan sw.Elapsed.TotalMilliseconds 1000.0 "test budget 1 s (target < 200 ms)"

            testCase "deeply nested and very long expressions do not overflow"
            <| fun () ->
                let depth = 100

                let nested =
                    String.replicate depth "if a then (" + "1" + String.replicate depth ") else 0"

                Expect.equal
                    (scoreOf $"module M\n\nlet f a = {nested}\n").Total
                    (depth * (depth + 1) / 2 + depth)
                    "nested"

                let pipeline = String.replicate 2000 " |> g"
                Expect.equal (scoreOf $"module M\n\nlet f x = x{pipeline}\n").Total 0 "long pipeline"
        ]
