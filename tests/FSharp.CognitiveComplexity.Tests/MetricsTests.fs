module FSharp.CognitiveComplexity.Tests.MetricsTests

open Expecto
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Tests.Parse

let private unitNamed name source =
    Units.units (parse source) |> List.find (fun u -> u.Name = name)

let private lines (source: string) name =
    let tree = parse source
    let text = source.Replace("\r\n", "\n").Split('\n')
    let u = Units.units tree |> List.find (fun u -> u.Name = name)
    let code = Metrics.codeLines text
    Metrics.lineCount (fun l -> code[l - 1]) u

let private depth source =
    let u = Units.units (parse source) |> List.head
    MatchNesting.maxDepth u.Bodies |> Option.map fst

[<Tests>]
let tests =
    testList
        "Metrics"
        [
            testCase "FCC003 counts curried groups and tuple elements; members exclude the self identifier"
            <| fun () ->
                let count name source =
                    Metrics.parameterCount (unitNamed name source)

                Expect.equal (count "f" "module M\n\nlet f a (b, c) d = 0\n") 4 "let f a (b, c) d"

                Expect.equal
                    (count "T.M" "module M\n\ntype T() =\n    member this.M(a, b) = 0\n")
                    2
                    "member this.M(a, b)"

                Expect.equal (count "f" "module M\n\nlet f () = 0\n") 0 "let f ()"

                Expect.equal
                    (count "T.Create" "module M\n\ntype T() =\n    static member Create(x) y = T()\n")
                    2
                    "static member Create(x) y"

                Expect.equal (count "v" "module M\n\nlet v = 1\n") 0 "a value"
                Expect.equal (count "f" "module M\n\nlet f (a: int) (b: string, c: bool) = 0\n") 3 "typed patterns"

                Expect.equal
                    (count "T.P" "module M\n\ntype T() =\n    member _.P with get () = 0 and set (v: int) = ()\n")
                    1
                    "property: the accessor with most"

            testCase "FCC004 ignores blank and comment-only lines"
            <| fun () ->
                let source =
                    "module M\n\nlet f () =\n\n    // comment\n    (* block *)\n    (*\n       multi-line block\n    *)\n    printfn \"a\" // trailing comment\n    printfn \"b\"\n"

                Expect.equal (lines source "f") 3 "header and two statements"

            testCase "FCC004 counts every line of a multi-line string, blank ones included"
            <| fun () ->
                let source =
                    "module M\n\nlet f () =\n    \"\"\"one\n\n// not a comment\nfour\"\"\"\n"

                Expect.equal (lines source "f") 5 "header and four string lines"

            testCase "FCC004: code next to block comments, comment markers in strings, doc comments, holes"
            <| fun () ->
                let count body =
                    lines ("module M\n\nlet f () =\n" + body + "\n") "f"

                Expect.equal (count "    (* a *) 1") 2 "code after a block comment on the same line"

                Expect.equal
                    (count "    1 (* opens\n\n    still a comment\n    *)")
                    2
                    "code before a block comment that closes later"

                Expect.equal (count "    (* x *) (* y *)\n    2") 2 "a line of only block comments"
                Expect.equal (count "    \"(* not a comment\"") 2 "(* inside a string"
                Expect.equal (count "    \"// not a comment\"") 2 "// inside a string"
                Expect.equal (count "    /// doc comment in a body\n    1") 2 "/// is a comment"

                Expect.equal
                    (count "    $\"\"\"a {g // hole comment\n               1} b\"\"\"")
                    3
                    "interpolated string with a comment in a hole"

                Expect.equal
                    (count "    $\"\"\"a {g\n               // only a comment\n               1} b\"\"\"")
                    3
                    "a comment-only line inside a hole"

            testCase "FCC004 counts the lines of inactive #if branches; #else and #endif are not code"
            <| fun () ->
                let source =
                    "module M\n\nlet f () =\n#if NEVER_DEFINED\n    1\n\n#else\n    2\n#endif\n"

                Expect.equal (lines source "f") 4 "header, #if, both branches' code"

            testCase "FCC004 is linear: a 1 MB line of comments is counted quickly"
            <| fun () ->
                let source =
                    "module M\n\nlet f () =\n    " + String.replicate 250_000 "(**)" + " 1\n"

                // Timed: the tokenizer pass (codeLines, where a quadratic regression would show) and lineCount.
                // Parsing is the compiler's work, not ours, and is left out.
                let tree = parse source
                let u = Units.units tree |> List.find (fun u -> u.Name = "f")
                let text = source.Split('\n')
                let sw = System.Diagnostics.Stopwatch.StartNew()
                let code = Metrics.codeLines text
                let count = Metrics.lineCount (fun l -> code[l - 1]) u
                let elapsed = sw.Elapsed.TotalSeconds
                Expect.equal count 2 "header and the line"
                Expect.isLessThan elapsed 5.0 "fast"

            testCase "FCC002: a single match has depth 1; case bodies, guards and lambdas in between nest"
            <| fun () ->
                Expect.equal (depth "module M\n\nlet f x = 0\n") None "no match"
                Expect.equal (depth "module M\n\nlet f x = match x with _ -> 0\n") (Some 1) "one match"

                Expect.equal
                    (depth
                        "module M\n\nlet f x = match x with Some y -> List.map (fun z -> match z with _ -> 0) y | None -> []\n")
                    (Some 2)
                    "through a lambda"

                Expect.equal
                    (depth "module M\n\nlet f x = match (match x with _ -> 0) with _ -> 1\n")
                    (Some 1)
                    "the scrutinee is not a case body"

                Expect.equal
                    (depth "module M\n\nlet f = function Some y when (match y with _ -> true) -> 1 | _ -> 0\n")
                    (Some 2)
                    "a guard counts"

                Expect.equal
                    (depth
                        "module M\n\nlet f x = task { match! x with Some y -> return (match y with _ -> 1) | None -> return 0 }\n")
                    (Some 2)
                    "match!"

            testCase "FCC002 looks through generic parents: records, tuples, object expressions, try/with, strings"
            <| fun () ->
                let inCase inner =
                    depth $"module M\n\nlet f x = match x with Some y -> {inner} | None -> failwith \"no\"\n"

                Expect.equal (inCase "{ A = (match y with _ -> 1) }") (Some 2) "record field"
                Expect.equal (inCase "(1, (match y with _ -> 1))") (Some 2) "tuple"

                Expect.equal
                    (inCase "{ new System.Object() with member _.ToString() = (match y with _ -> \"\") }")
                    (Some 2)
                    "object expression member"

                Expect.equal (inCase "(try (match y with _ -> 1) with _ -> 0)") (Some 2) "try/with body"
                Expect.equal (inCase "$\"{(match y with _ -> 1)}\"") (Some 2) "interpolated string hole"

            testCase "FCC002 points at the first deepest match keyword"
            <| fun () ->
                let u =
                    unitNamed
                        "f"
                        "module M\n\nlet f x =\n    match x with\n    | 1 -> (match x with _ -> 0)\n    | _ -> (function _ -> 0) x\n"

                match MatchNesting.maxDepth u.Bodies with
                | Some(2, r) -> Expect.equal (r.StartLine, r.StartColumn) (5, 12) "the inner match on line 5"
                | other -> failtestf "%A" other
        ]
