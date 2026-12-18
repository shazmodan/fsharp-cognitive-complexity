/// Units of measurement (plan §3): top-level `let` bindings in modules, `let` bindings in classes,
/// and members of types. Inner functions and lambdas belong to their enclosing unit.
module FSharp.CognitiveComplexity.Units

open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text

/// One unit of measurement.
type CodeUnit =
    {
        /// The name as written: `validate`, `TokenService.Validate`, `(|Even|Odd|)` or
        /// `<anonymous at line l>`.
        Name: string
        /// The range of the name identifier (the whole pattern for anonymous units).
        NameRange: range
        /// The range of the whole unit (head and body).
        Range: range
        /// The unit's bindings: one, or the getter and setter of a property. Empty for `member val`.
        Bindings: SynBinding list
        /// The expressions that are scored: one per binding, or the initializer of `member val`.
        Bodies: SynExpr list
        /// Names of the `let rec … and …` group the unit belongs to (empty if not recursive).
        RecursiveGroup: Set<string>
    }

let private identText (ident: Ident) (trivia: IdentTrivia option) =
    match trivia with
    | Some(IdentTrivia.OriginalNotation text) -> text
    | Some(IdentTrivia.OriginalNotationWithParen(text = text)) -> "(" + text + ")"
    | Some(IdentTrivia.HasParenthesis _) -> "(" + ident.idText + ")"
    | None -> ident.idText

let private lastIdent (SynLongIdent(id = ids; trivia = trivia)) =
    match List.tryLast ids with
    | None -> None
    | Some ident ->
        let tr =
            if trivia.Length = ids.Length then
                List.last trivia
            else
                None

        Some(identText ident tr, ident.idRange)

/// The declared name of a binding's head pattern: `f` in `let f x = …`, `x` in `let x: int = …`,
/// `Validate` in `member this.Validate() = …`. Other patterns (tuples, wildcards, unions) have none.
let rec bindingName (pat: SynPat) : (string * range) option =
    System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()

    match pat with
    | SynPat.Named(ident = SynIdent(ident, trivia)) -> Some(identText ident trivia, ident.idRange)
    | SynPat.LongIdent(longDotId = lid) -> lastIdent lid
    | SynPat.Typed(pat = p)
    | SynPat.Attrib(pat = p) -> bindingName p
    | SynPat.Paren(pat = SynPat.Named _ as p) -> bindingName p
    | _ -> None

/// Whether a binding declares parameters (`let f x = …`), as opposed to a value.
let hasParameters (SynBinding(headPat = pat)) =
    let rec go pat =
        match pat with
        | SynPat.LongIdent(argPats = SynArgPats.Pats(_ :: _)) -> true
        | SynPat.LongIdent(argPats = SynArgPats.NamePatPairs(pats = _ :: _)) -> true
        | SynPat.Typed(pat = p)
        | SynPat.Attrib(pat = p) -> go p
        | _ -> false

    go pat

/// The bindings and extra scored expressions of a member definition (members of types, object
/// expressions and interface implementations).
let rec memberParts (m: SynMemberDefn) : (SynBinding list * SynExpr list) list =
    System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()

    match m with
    | SynMemberDefn.Member(memberDefn = b) -> [ [ b ], [] ]
    | SynMemberDefn.GetSetMember(memberDefnForGet = get; memberDefnForSet = set) ->
        let bs = List.choose id [ get; set ]
        if bs.IsEmpty then [] else [ bs, [] ]
    | SynMemberDefn.AutoProperty(synExpr = e) -> [ [], [ e ] ]
    | SynMemberDefn.LetBindings(bindings = bs) -> bs |> List.map (fun b -> [ b ], [])
    | SynMemberDefn.Interface(members = Some ms) -> ms |> List.collect memberParts
    | SynMemberDefn.Interface(members = None)
    | SynMemberDefn.Open _
    | SynMemberDefn.ImplicitCtor _
    | SynMemberDefn.ImplicitInherit _
    | SynMemberDefn.AbstractSlot _
    | SynMemberDefn.Inherit _
    | SynMemberDefn.ValField _
    | SynMemberDefn.NestedType _ -> []

let private anonymous (r: range) = $"<anonymous at line {r.StartLine}>"

let private bindingUnit (prefix: string) (group: Set<string>) (SynBinding(headPat = pat; expr = body) as b) =
    // `range` of a binding covers only its left-hand side.
    let r = b.RangeOfBindingWithRhs

    let name, nameRange =
        match bindingName pat with
        | Some(n, nr) -> prefix + n, nr
        | None -> anonymous pat.Range, pat.Range

    {
        Name = name
        NameRange = nameRange
        Range = r
        Bindings = [ b ]
        Bodies = [ body ]
        RecursiveGroup = group
    }

let private isDo (SynBinding(kind = kind)) = kind = SynBindingKind.Do

let private letUnits prefix isRec (bindings: SynBinding list) =
    let bindings = bindings |> List.filter (isDo >> not)

    let group =
        if isRec then
            bindings
            |> List.choose (fun (SynBinding(headPat = p)) -> bindingName p |> Option.map fst)
            |> Set.ofList
        else
            Set.empty

    bindings |> List.map (bindingUnit prefix group)

let private memberUnits (typeName: string) (m: SynMemberDefn) =
    match m with
    | SynMemberDefn.LetBindings(bindings = bs; isRecursive = isRec) -> letUnits "" isRec bs
    | SynMemberDefn.AutoProperty(ident = ident; synExpr = e; range = r) ->
        [
            {
                Name = typeName + "." + ident.idText
                NameRange = ident.idRange
                Range = r
                Bindings = []
                Bodies = [ e ]
                RecursiveGroup = Set.empty
            }
        ]
    | _ ->
        memberParts m
        |> List.choose (fun (bindings, _) ->
            match bindings with
            | [] -> None
            | first :: _ ->
                let u = bindingUnit (typeName + ".") Set.empty first

                Some
                    { u with
                        Bindings = bindings
                        Bodies = bindings |> List.map (fun (SynBinding(expr = e)) -> e)
                        Range =
                            bindings
                            |> List.map (fun b -> b.RangeOfBindingWithRhs)
                            |> List.reduce Range.unionRanges
                    })

let private typeUnits (SynTypeDefn(typeInfo = SynComponentInfo(longId = longId); typeRepr = repr; members = members)) =
    let typeName =
        longId
        |> List.tryLast
        |> Option.map (fun i -> i.idText)
        |> Option.defaultValue "?"

    let reprMembers =
        match repr with
        | SynTypeDefnRepr.ObjectModel(members = ms) -> ms
        | SynTypeDefnRepr.Simple _
        | SynTypeDefnRepr.Exception _ -> []

    reprMembers @ members |> List.collect (memberUnits typeName)

let rec private declUnits (decls: SynModuleDecl list) =
    decls
    |> List.collect (fun decl ->
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()

        match decl with
        | SynModuleDecl.Let(isRecursive = isRec; bindings = bindings) -> letUnits "" isRec bindings
        | SynModuleDecl.NestedModule(decls = inner) -> declUnits inner
        | SynModuleDecl.Types(typeDefns = types) -> types |> List.collect typeUnits
        | SynModuleDecl.Exception(exnDefn = SynExceptionDefn(exnRepr = repr; members = members)) ->
            let (SynExceptionDefnRepr(caseName = SynUnionCase(ident = SynIdent(ident, _)))) =
                repr

            members |> List.collect (memberUnits ident.idText)
        | SynModuleDecl.NamespaceFragment(SynModuleOrNamespace(decls = inner)) -> declUnits inner
        | SynModuleDecl.ModuleAbbrev _
        | SynModuleDecl.Expr _
        | SynModuleDecl.Open _
        | SynModuleDecl.Attributes _
        | SynModuleDecl.HashDirective _ -> [])

/// All units of an implementation file, in declaration order. Signature files have none.
/// Throws InsufficientExecutionStackException if declarations are nested too deeply to walk.
let units (input: ParsedInput) : CodeUnit list =
    match input with
    | ParsedInput.ImplFile(ParsedImplFileInput(contents = modules)) ->
        modules
        |> List.collect (fun (SynModuleOrNamespace(decls = decls)) -> declUnits decls)
    | ParsedInput.SigFile _ -> []

/// A named top-level binding, used by the scaffolding hello analyzer (FCC000, ADR-006).
type NamedBinding = { Name: string; NameRange: range }

let rec private declBindings (decls: SynModuleDecl list) =
    decls
    |> List.collect (fun decl ->
        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack()

        match decl with
        | SynModuleDecl.Let(bindings = bindings) ->
            bindings
            |> List.choose (fun (SynBinding(headPat = p)) -> bindingName p)
            |> List.map (fun (n, r) -> { Name = n; NameRange = r })
        | SynModuleDecl.NestedModule(decls = inner) -> declBindings inner
        | _ -> [])

/// All top-level `let` bindings (including those in nested modules) of an implementation file.
let topLevelBindings (input: ParsedInput) : NamedBinding list =
    match input with
    | ParsedInput.ImplFile(ParsedImplFileInput(contents = modules)) ->
        modules
        |> List.collect (fun (SynModuleOrNamespace(decls = decls)) -> declBindings decls)
    | ParsedInput.SigFile _ -> []
