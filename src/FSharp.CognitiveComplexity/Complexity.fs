/// Cognitive complexity for F# (docs/spec.md, plan §4), computed from the untyped AST.
module FSharp.CognitiveComplexity.Complexity

open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity.Units

/// One increment: what caused it, how much it adds and where.
type Contribution =
    {
        Construct: string
        Increment: int
        Range: range
    }

/// The score of an expression or unit, with contributions in source order.
type Score =
    {
        Total: int
        Contributions: Contribution list
        /// The expression was too deeply nested to walk on the available stack; the score covers
        /// only the part that was walked.
        Incomplete: bool
    }

/// Constructs whose increment grows with nesting (spec §4.1).
let structuralConstructs =
    set [ "if"; "match"; "match!"; "function"; "try/with"; "for"; "while"; "while!" ]

let private keyword (r: range) (length: int) =
    Range.mkRange r.FileName r.Start (Position.mkPos r.StartLine (r.StartColumn + length))

/// `a && b` / `a || b`: the operator, its range and both operands.
let private booleanOp (e: SynExpr) =
    match e with
    | SynExpr.App(isInfix = false; funcExpr = SynExpr.App(isInfix = true; funcExpr = op; argExpr = l); argExpr = r) ->
        match op with
        | SynExpr.LongIdent(longDotId = SynLongIdent(id = [ ident ]))
        | SynExpr.Ident ident ->
            match ident.idText with
            | "op_BooleanAnd" -> Some("&&", ident.idRange, l, r)
            | "op_BooleanOr" -> Some("||", ident.idRange, l, r)
            | _ -> None
        | _ -> None
    | _ -> None

/// The callee of an application, if it is a plain name: `f` in `f x` and `f<int> x`.
let rec private calleeName (e: SynExpr) =
    match e with
    | SynExpr.Ident ident
    | SynExpr.LongIdent(longDotId = SynLongIdent(id = [ ident ])) -> Some ident
    | SynExpr.TypeApp(expr = x) -> calleeName x
    | _ -> None

type private Walker(acc: ResizeArray<Contribution>) =
    member _.Add(construct, increment, range) =
        acc.Add
            {
                Construct = construct
                Increment = increment
                Range = range
            }

    member w.Visit(recNames: Set<string>, n: int, e: SynExpr) : unit =
        // Throws InsufficientExecutionStackException (caught by the score functions) instead of
        // overflowing the stack, which would kill the host process.
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()
        let visit = fun n e -> w.Visit(recNames, n, e)
        let visitOpt = fun n e -> Option.iter (visit n) e

        match booleanOp e with
        | Some _ -> w.Boolean(recNames, n, e)
        | None ->

            match e with
            | SynExpr.IfThenElse(ifExpr = c; thenExpr = t; elseExpr = el; trivia = tr) ->
                w.Add("if", 1 + n, keyword tr.IfKeyword 2)
                visit n c
                visit (n + 1) t
                w.ElseBranch(recNames, n, tr.ElseKeyword, el)
            | SynExpr.Match(expr = x; clauses = clauses; trivia = tr) ->
                w.Add("match", 1 + n, tr.MatchKeyword)
                visit n x
                w.Clauses(recNames, n, clauses)
            | SynExpr.MatchBang(expr = x; clauses = clauses; trivia = tr) ->
                w.Add("match!", 1 + n, tr.MatchBangKeyword)
                visit n x
                w.Clauses(recNames, n, clauses)
            | SynExpr.MatchLambda(keywordRange = kw; matchClauses = clauses) ->
                w.Add("function", 1 + n, kw)
                w.Clauses(recNames, n, clauses)
            | SynExpr.TryWith(tryExpr = t; withCases = clauses; trivia = tr) ->
                visit n t
                w.Add("try/with", 1 + n, tr.WithKeyword)
                w.Clauses(recNames, n, clauses)
            | SynExpr.TryFinally(tryExpr = t; finallyExpr = f) ->
                visit n t
                visit n f
            | SynExpr.For(identBody = from; toBody = upTo; doBody = body; range = r) ->
                w.Add("for", 1 + n, keyword r 3)
                visit n from
                visit n upTo
                visit (n + 1) body
            | SynExpr.ForEach(enumExpr = source; bodyExpr = body; range = r) ->
                w.Add("for", 1 + n, keyword r 3)
                visit n source
                visit (n + 1) body
            | SynExpr.While(whileExpr = c; doExpr = body; range = r) ->
                w.Add("while", 1 + n, keyword r 5)
                visit n c
                visit (n + 1) body
            | SynExpr.WhileBang(whileExpr = c; doExpr = body; range = r) ->
                w.Add("while!", 1 + n, keyword r 6)
                visit n c
                visit (n + 1) body
            | SynExpr.Lambda(inLambdaSeq = true; body = body) -> visit n body
            | SynExpr.Lambda(parsedData = Some(_, body))
            | SynExpr.Lambda(body = body) -> visit (n + 1) body
            | SynExpr.DotLambda(expr = body) -> visit (n + 1) body
            | SynExpr.ObjExpr(argOptions = args; bindings = bindings; members = members; extraImpls = impls) ->
                args |> Option.iter (fun (a, _) -> visit n a)

                for SynBinding(expr = body) in bindings do
                    visit (n + 1) body

                let memberBodies =
                    members @ (impls |> List.collect (fun (SynInterfaceImpl(members = ms)) -> ms))
                    |> List.collect memberParts
                    |> List.collect (fun (bs, extra) -> (bs |> List.map (fun (SynBinding(expr = b)) -> b)) @ extra)

                let implBindings =
                    impls
                    |> List.collect (fun (SynInterfaceImpl(bindings = bs)) -> bs)
                    |> List.map (fun (SynBinding(expr = b)) -> b)

                for body in memberBodies @ implBindings do
                    visit (n + 1) body
            | SynExpr.LetOrUse lu ->
                let names =
                    lu.Bindings
                    |> List.choose (fun (SynBinding(headPat = p)) -> bindingName p |> Option.map fst)
                    |> Set.ofList

                // Inside a `let rec` group its names are recursive; after any binding, its names
                // shadow outer recursive names.
                let inner =
                    if lu.IsRecursive && not names.IsEmpty then
                        Set.union recNames names
                    else
                        recNames

                let following =
                    if names.IsEmpty || recNames.IsEmpty then
                        recNames
                    else
                        Set.difference recNames names

                for SynBinding(expr = body) as b in lu.Bindings do
                    w.Visit(inner, (if hasParameters b then n + 1 else n), body)

                w.Visit(following, n, lu.Body)
            | SynExpr.App(funcExpr = f; argExpr = arg) ->
                match calleeName f with
                | Some ident when recNames.Contains ident.idText -> w.Add("recursion", 1, ident.idRange)
                | _ -> ()

                visit n f
                visit n arg
            | SynExpr.Sequential _ ->
                // Statement lists can be long: walk the spine in a loop.
                let mutable current = e
                let mutable go = true

                while go do
                    match current with
                    | SynExpr.Sequential(expr1 = a; expr2 = b) ->
                        visit n a
                        current <- b
                    | last ->
                        visit n last
                        go <- false
            | SynExpr.Paren(expr = x)
            | SynExpr.Typed(expr = x)
            | SynExpr.New(expr = x)
            | SynExpr.ArrayOrListComputed(expr = x)
            | SynExpr.IndexFromEnd(expr = x)
            | SynExpr.ComputationExpr(expr = x)
            | SynExpr.Do(expr = x)
            | SynExpr.Assert(expr = x)
            | SynExpr.TypeApp(expr = x)
            | SynExpr.Lazy(expr = x)
            | SynExpr.LongIdentSet(expr = x)
            | SynExpr.DotGet(expr = x)
            | SynExpr.TypeTest(expr = x)
            | SynExpr.Upcast(expr = x)
            | SynExpr.Downcast(expr = x)
            | SynExpr.InferredUpcast(expr = x)
            | SynExpr.InferredDowncast(expr = x)
            | SynExpr.AddressOf(expr = x)
            | SynExpr.TraitCall(argExpr = x)
            | SynExpr.YieldOrReturn(expr = x)
            | SynExpr.YieldOrReturnFrom(expr = x)
            | SynExpr.DoBang(expr = x)
            | SynExpr.LibraryOnlyUnionCaseFieldGet(expr = x)
            | SynExpr.FromParseError(expr = x)
            | SynExpr.DiscardAfterMissingQualificationAfterDot(expr = x)
            | SynExpr.Fixed(expr = x)
            | SynExpr.DebugPoint(innerExpr = x) -> visit n x
            | SynExpr.Quote(operator = a; quotedExpr = b)
            | SynExpr.DotSet(targetExpr = a; rhsExpr = b)
            | SynExpr.Set(targetExpr = a; rhsExpr = b)
            | SynExpr.DotIndexedGet(objectExpr = a; indexArgs = b)
            | SynExpr.NamedIndexedPropertySet(expr1 = a; expr2 = b)
            | SynExpr.JoinIn(lhsExpr = a; rhsExpr = b)
            | SynExpr.LibraryOnlyStaticOptimization(expr = a; optimizedExpr = b)
            | SynExpr.LibraryOnlyUnionCaseFieldSet(expr = a; rhsExpr = b)
            | SynExpr.Dynamic(funcExpr = a; argExpr = b) ->
                visit n a
                visit n b
            | SynExpr.DotIndexedSet(objectExpr = a; indexArgs = b; valueExpr = c)
            | SynExpr.DotNamedIndexedPropertySet(targetExpr = a; argExpr = b; rhsExpr = c)
            | SynExpr.SequentialOrImplicitYield(expr1 = a; expr2 = b; ifNotStmt = c) ->
                visit n a
                visit n b
                visit n c
            | SynExpr.IndexRange(expr1 = a; expr2 = b) ->
                visitOpt n a
                visitOpt n b
            | SynExpr.Tuple(exprs = xs)
            | SynExpr.ArrayOrList(exprs = xs)
            | SynExpr.LibraryOnlyILAssembly(args = xs) -> List.iter (visit n) xs
            | SynExpr.Record(baseInfo = baseInfo; copyInfo = copyInfo; recordFields = fields) ->
                baseInfo |> Option.iter (fun (_, a, _, _, _) -> visit n a)
                copyInfo |> Option.iter (fun (a, _) -> visit n a)

                for f in fields do
                    match f with
                    | SynExprRecordFieldOrSpread.Field(field = SynExprRecordField(expr = x)) -> visitOpt n x
                    | SynExprRecordFieldOrSpread.Spread(spread = SynExprSpread(expr = x)) -> visit n x
            | SynExpr.AnonRecd(copyInfo = copyInfo; recordFields = fields) ->
                copyInfo |> Option.iter (fun (a, _) -> visit n a)

                for f in fields do
                    match f with
                    | SynExprAnonRecordFieldOrSpread.Field(field = SynExprAnonRecordField(expr = x)) -> visit n x
                    | SynExprAnonRecordFieldOrSpread.Spread(spread = SynExprSpread(expr = x)) -> visit n x
            | SynExpr.InterpolatedString(contents = parts) ->
                for p in parts do
                    match p with
                    | SynInterpolatedStringPart.FillExpr(fillExpr = x) -> visit n x
                    | SynInterpolatedStringPart.String _ -> ()
            | SynExpr.Ident _
            | SynExpr.Const _
            | SynExpr.Typar _
            | SynExpr.LongIdent _
            | SynExpr.Null _
            | SynExpr.ImplicitZero _
            | SynExpr.ArbitraryAfterError _ -> ()

    /// The rest of an if-chain: any `if` that is directly the else branch is a link (`elif` or
    /// `else if`, plan §4.2), walked in a loop because chains can be long.
    member w.ElseBranch(recNames, n, elseKeyword: range option, el: SynExpr option) =
        let mutable elseKeyword = elseKeyword
        let mutable current = el

        while current.IsSome do
            match current.Value with
            | SynExpr.IfThenElse(ifExpr = c; thenExpr = t; elseExpr = next; trivia = tr) ->
                w.Add((if tr.IsElif then "elif" else "else if"), 1, keyword tr.IfKeyword (if tr.IsElif then 4 else 2))
                w.Visit(recNames, n, c)
                w.Visit(recNames, n + 1, t)
                elseKeyword <- tr.ElseKeyword
                current <- next
            | e ->
                w.Add("else", 1, defaultArg elseKeyword e.Range)
                w.Visit(recNames, n + 1, e)
                current <- None

    member w.Clauses(recNames, n, clauses: SynMatchClause list) =
        for SynMatchClause(whenExpr = guard; resultExpr = body) in clauses do
            match guard with
            | Some g ->
                w.Add("when", 1, g.Range)
                w.Visit(recNames, n + 1, g)
            | None -> ()

            w.Visit(recNames, n + 1, body)

    /// A maximal `&&`/`||` expression: +1 per run of the same operator (through parentheses);
    /// operands, including `not (…)`, are scored on their own.
    member w.Boolean(recNames, n, e: SynExpr) =
        let ops = ResizeArray<string * range>()
        let operands = ResizeArray<SynExpr>()

        // In-order traversal with an explicit stack: operator chains can be very long.
        let pending = System.Collections.Generic.Stack<Choice<SynExpr, string * range>>()
        pending.Push(Choice1Of2 e)

        while pending.Count > 0 do
            match pending.Pop() with
            | Choice2Of2 op -> ops.Add op
            | Choice1Of2 x ->
                match booleanOp x with
                | Some(op, opRange, l, r) ->
                    pending.Push(Choice1Of2 r)
                    pending.Push(Choice2Of2(op, opRange))
                    pending.Push(Choice1Of2 l)
                | None ->
                    match x with
                    | SynExpr.Paren(expr = inner) when (booleanOp inner).IsSome -> pending.Push(Choice1Of2 inner)
                    | _ -> operands.Add x

        let mutable previous = ""

        for op, range in ops do
            if op <> previous then
                w.Add(op, 1, range)
                previous <- op

        for x in operands do
            w.Visit(recNames, n, x)

let private finish (acc: ResizeArray<Contribution>) (incomplete: bool) =
    let contributions =
        acc
        |> Seq.sortBy (fun c -> c.Range.StartLine, c.Range.StartColumn)
        |> List.ofSeq

    {
        Total = contributions |> List.sumBy (fun c -> c.Increment)
        Contributions = contributions
        Incomplete = incomplete
    }

let private walk (recursiveNames: Set<string>) (bodies: SynExpr list) =
    let acc = ResizeArray()
    let walker = Walker(acc)

    let incomplete =
        try
            for body in bodies do
                walker.Visit(recursiveNames, 0, body)

            false
        with :? System.InsufficientExecutionStackException ->
            true

    finish acc incomplete

/// Scores an expression at nesting level 0; calls to `recursiveNames` count as recursion.
let scoreExpr (recursiveNames: Set<string>) (e: SynExpr) : Score = walk recursiveNames [ e ]

/// The body of a unit as scored: a return-type annotation (`let f x : int = …`) is not part of it.
let rec private unitBody (e: SynExpr) =
    match e with
    | SynExpr.Typed(expr = x) -> unitBody x
    | _ -> e

/// Scores a unit: the sum over its bodies (a property's getter and setter count together).
let scoreUnit (u: CodeUnit) : Score =
    walk u.RecursiveGroup (u.Bodies |> List.map unitBody)
