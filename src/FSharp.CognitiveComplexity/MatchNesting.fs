/// FCC002: how deeply `match`/`function`/`match!` are nested inside other matches' case bodies.
module FSharp.CognitiveComplexity.MatchNesting

open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

/// A match expression's keyword range and its clauses; `None` for other expressions.
let private asMatch (e: SynExpr) =
    match e with
    | SynExpr.Match(clauses = clauses; trivia = tr) -> Some(tr.MatchKeyword, clauses)
    | SynExpr.MatchBang(clauses = clauses; trivia = tr) -> Some(tr.MatchBangKeyword, clauses)
    | SynExpr.MatchLambda(keywordRange = kw; matchClauses = clauses) -> Some(kw, clauses)
    | _ -> None

/// The deepest match nesting in `bodies` and the keyword of the first match at that depth (source
/// order); `None` if there is no match. A single match has depth 1; a match in a case body (or a
/// `when` guard) of another has one more, also with lambdas in between. Iterative.
let maxDepth (bodies: SynExpr list) : (int * range) option =
    let pending = System.Collections.Generic.Stack<SynExpr * int>()

    for b in List.rev bodies do
        pending.Push(b, 0)

    let mutable best: (int * range) option = None

    let better depth (r: range) =
        match best with
        | None -> true
        | Some(d, br) -> depth > d || (depth = d && Position.posLt r.Start br.Start)

    while pending.Count > 0 do
        let e, enclosing = pending.Pop()

        match asMatch e with
        | Some(keyword, clauses) ->
            let depth = enclosing + 1

            if better depth keyword then
                best <- Some(depth, keyword)

            for x in List.rev (Syntax.clauseExprs clauses) do
                pending.Push(x, depth)

            match e with
            | SynExpr.Match(expr = scrutinee)
            | SynExpr.MatchBang(expr = scrutinee) -> pending.Push(scrutinee, enclosing)
            | _ -> ()
        | None ->
            for c in List.rev (Syntax.children e) do
                pending.Push(c, enclosing)

    best
