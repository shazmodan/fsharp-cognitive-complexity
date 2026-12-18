/// Hostile depth: syntax trees far deeper than real code, built directly (the parser would
/// reject or overflow on such sources). Scoring must neither crash nor overflow the stack.
module FSharp.CognitiveComplexity.Tests.DeepTests

open Expecto
open FSharp.Compiler.Syntax
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Tests.Parse

/// The body of the single unit `f` in a parsed source.
let private bodyOf (source: string) =
    let u = Units.units (parse source) |> List.find (fun u -> u.Name = "f")
    List.head u.Bodies

let private size = 200_000

[<Tests>]
let tests =
    testList
        "Deep"
        [
            testCase "a very long statement list is scored completely"
            <| fun () ->
                match bodyOf "module M\n\nlet f () =\n    a ()\n    b ()\n" with
                | SynExpr.Sequential(dp, isTrue, first, last, r, tr) ->
                    let mutable e = last

                    for _ in 1..size do
                        e <- SynExpr.Sequential(dp, isTrue, first, e, r, tr)

                    let score = Complexity.scoreExpr Set.empty e
                    Expect.isFalse score.Incomplete "complete"
                    Expect.equal score.Total 0 "total"
                | other -> failtestf "unexpected shape %A" other

            testCase "a very long && chain is scored completely, as one sequence"
            <| fun () ->
                match bodyOf "module M\n\nlet f a b = a && b\n" with
                | SynExpr.App(flag, false, SynExpr.App(flag2, true, op, left, r2), right, r) ->
                    let mutable e = left

                    for _ in 1..size do
                        e <- SynExpr.App(flag, false, SynExpr.App(flag2, true, op, e, r2), right, r)

                    let score = Complexity.scoreExpr Set.empty e
                    Expect.isFalse score.Incomplete "complete"
                    Expect.equal score.Total 1 "one run of &&"
                | other -> failtestf "unexpected shape %A" other

            testCase "a very long elif chain is scored completely"
            <| fun () ->
                match bodyOf "module M\n\nlet f x = if a then 1 elif b then 2 else 3\n" with
                | SynExpr.IfThenElse(c, t, Some(SynExpr.IfThenElse(c2, t2, final, sp2, err2, r2, tr2)), sp, err, r, tr) ->
                    let mutable chain = final

                    for _ in 1..size do
                        chain <- Some(SynExpr.IfThenElse(c2, t2, chain, sp2, err2, r2, tr2))

                    let score =
                        Complexity.scoreExpr Set.empty (SynExpr.IfThenElse(c, t, chain, sp, err, r, tr))

                    Expect.isFalse score.Incomplete "complete"
                    Expect.equal score.Total (size + 2) "if, links, else"
                | other -> failtestf "unexpected shape %A" other

            testCase "very deep nesting stops with an incomplete score instead of overflowing"
            <| fun () ->
                // Left-nested applications (the shape of a pipeline) recurse on the function part.
                match bodyOf "module M\n\nlet f x = g x\n" with
                | SynExpr.App(flag, isInfix, g, x, r) ->
                    let mutable e = g

                    for _ in 1..size do
                        e <- SynExpr.App(flag, isInfix, e, x, r)

                    let score = Complexity.scoreExpr Set.empty e
                    Expect.isTrue score.Incomplete "incomplete"
                | other -> failtestf "unexpected shape %A" other

            testCase "deep nesting inside a match still reports what was walked"
            <| fun () ->
                match bodyOf "module M\n\nlet f x = match x with | _ -> g x\n" with
                | SynExpr.Match(dp,
                                scrutinee,
                                [ SynMatchClause(pat, guard, SynExpr.App(flag, isInfix, g, x, ar), cr, cdp, ctr) ],
                                r,
                                tr) ->
                    let mutable e = g

                    for _ in 1..size do
                        e <- SynExpr.App(flag, isInfix, e, x, ar)

                    let clause = SynMatchClause(pat, guard, e, cr, cdp, ctr)

                    let score =
                        Complexity.scoreExpr Set.empty (SynExpr.Match(dp, scrutinee, [ clause ], r, tr))

                    Expect.isTrue score.Incomplete "incomplete"
                    Expect.equal score.Total 1 "the match was counted"
                | other -> failtestf "unexpected shape %A" other

            testCase "scoreUnit reports an incomplete score for a too-deep unit body"
            <| fun () ->
                let u = Units.units (parse "module M\n\nlet f x = g x\n") |> List.head

                match List.head u.Bodies with
                | SynExpr.App(flag, isInfix, g, x, r) ->
                    let mutable e = g

                    for _ in 1..size do
                        e <- SynExpr.App(flag, isInfix, e, x, r)

                    let score = Complexity.scoreUnit { u with Bodies = [ e ] }
                    Expect.isTrue score.Incomplete "incomplete"
                | other -> failtestf "unexpected shape %A" other
        ]
