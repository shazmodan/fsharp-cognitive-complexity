/// Generic access to the untyped syntax tree.
module FSharp.CognitiveComplexity.Syntax

open FSharp.Compiler.Syntax
open FSharp.CognitiveComplexity.Units

/// The guard (if any) and body of each match clause.
let clauseExprs (clauses: SynMatchClause list) =
    clauses
    |> List.collect (fun (SynMatchClause(whenExpr = guard; resultExpr = body)) -> Option.toList guard @ [ body ])

let private bindingBody (SynBinding(expr = body)) = body

/// The direct sub-expressions of an expression, in source order: every expression reachable without
/// passing through another expression (binding bodies of `let` and object expressions included).
/// The match is exhaustive, so a new FCS case fails the build instead of being skipped silently.
let children (e: SynExpr) : SynExpr list =
    match e with
    | SynExpr.Lambda(parsedData = Some(_, body))
    | SynExpr.Lambda(body = body) -> [ body ]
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
    | SynExpr.DotLambda(expr = x)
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
    | SynExpr.DebugPoint(innerExpr = x) -> [ x ]
    | SynExpr.Quote(operator = a; quotedExpr = b)
    | SynExpr.App(funcExpr = a; argExpr = b)
    | SynExpr.Sequential(expr1 = a; expr2 = b)
    | SynExpr.DotSet(targetExpr = a; rhsExpr = b)
    | SynExpr.Set(targetExpr = a; rhsExpr = b)
    | SynExpr.DotIndexedGet(objectExpr = a; indexArgs = b)
    | SynExpr.NamedIndexedPropertySet(expr1 = a; expr2 = b)
    | SynExpr.JoinIn(lhsExpr = a; rhsExpr = b)
    | SynExpr.LibraryOnlyStaticOptimization(expr = a; optimizedExpr = b)
    | SynExpr.LibraryOnlyUnionCaseFieldSet(expr = a; rhsExpr = b)
    | SynExpr.Dynamic(funcExpr = a; argExpr = b)
    | SynExpr.TryFinally(tryExpr = a; finallyExpr = b)
    | SynExpr.While(whileExpr = a; doExpr = b)
    | SynExpr.WhileBang(whileExpr = a; doExpr = b)
    | SynExpr.ForEach(enumExpr = a; bodyExpr = b) -> [ a; b ]
    | SynExpr.DotIndexedSet(objectExpr = a; indexArgs = b; valueExpr = c)
    | SynExpr.DotNamedIndexedPropertySet(targetExpr = a; argExpr = b; rhsExpr = c)
    | SynExpr.SequentialOrImplicitYield(expr1 = a; expr2 = b; ifNotStmt = c)
    | SynExpr.For(identBody = a; toBody = b; doBody = c) -> [ a; b; c ]
    | SynExpr.IfThenElse(ifExpr = c; thenExpr = t; elseExpr = el) -> c :: t :: Option.toList el
    | SynExpr.Match(expr = x; clauses = clauses)
    | SynExpr.MatchBang(expr = x; clauses = clauses)
    | SynExpr.TryWith(tryExpr = x; withCases = clauses) -> x :: clauseExprs clauses
    | SynExpr.MatchLambda(matchClauses = clauses) -> clauseExprs clauses
    | SynExpr.IndexRange(expr1 = a; expr2 = b) -> Option.toList a @ Option.toList b
    | SynExpr.Tuple(exprs = xs)
    | SynExpr.ArrayOrList(exprs = xs)
    | SynExpr.LibraryOnlyILAssembly(args = xs) -> xs
    | SynExpr.Record(baseInfo = baseInfo; copyInfo = copyInfo; recordFields = fields) ->
        [
            yield! baseInfo |> Option.map (fun (_, a, _, _, _) -> a) |> Option.toList
            yield! copyInfo |> Option.map fst |> Option.toList
            for f in fields do
                match f with
                | SynExprRecordFieldOrSpread.Field(field = SynExprRecordField(expr = x)) -> yield! Option.toList x
                | SynExprRecordFieldOrSpread.Spread(spread = SynExprSpread(expr = x)) -> yield x
        ]
    | SynExpr.AnonRecd(copyInfo = copyInfo; recordFields = fields) ->
        [
            yield! copyInfo |> Option.map fst |> Option.toList
            for f in fields do
                match f with
                | SynExprAnonRecordFieldOrSpread.Field(field = SynExprAnonRecordField(expr = x))
                | SynExprAnonRecordFieldOrSpread.Spread(spread = SynExprSpread(expr = x)) -> yield x
        ]
    | SynExpr.InterpolatedString(contents = parts) ->
        parts
        |> List.choose (fun p ->
            match p with
            | SynInterpolatedStringPart.FillExpr(fillExpr = x) -> Some x
            | SynInterpolatedStringPart.String _ -> None)
    | SynExpr.ObjExpr(argOptions = args; bindings = bindings; members = members; extraImpls = impls) ->
        [
            yield! args |> Option.map fst |> Option.toList
            yield! bindings |> List.map bindingBody
            for (bs, extra) in
                members @ (impls |> List.collect (fun (SynInterfaceImpl(members = ms)) -> ms))
                |> List.collect memberParts do
                yield! bs |> List.map bindingBody
                yield! extra
            yield!
                impls
                |> List.collect (fun (SynInterfaceImpl(bindings = bs)) -> bs)
                |> List.map bindingBody
        ]
    | SynExpr.LetOrUse lu -> (lu.Bindings |> List.map bindingBody) @ [ lu.Body ]
    | SynExpr.Ident _
    | SynExpr.Const _
    | SynExpr.Typar _
    | SynExpr.LongIdent _
    | SynExpr.Null _
    | SynExpr.ImplicitZero _
    | SynExpr.ArbitraryAfterError _ -> []

/// Every expression in `roots` and below them, visited without recursion (hostile trees can be
/// arbitrarily deep). `f` gets each expression once, parents before children.
let iterExprs (f: SynExpr -> unit) (roots: SynExpr list) =
    let pending = System.Collections.Generic.Stack<SynExpr>()

    for r in List.rev roots do
        pending.Push r

    while pending.Count > 0 do
        let e = pending.Pop()
        f e

        for c in List.rev (children e) do
            pending.Push c
