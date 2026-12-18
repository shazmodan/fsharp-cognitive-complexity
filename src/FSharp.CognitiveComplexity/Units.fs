/// Units of measurement: top-level bindings and type members found in an untyped parse tree.
module FSharp.CognitiveComplexity.Units

open FSharp.Compiler.Syntax
open FSharp.Compiler.Text

/// A named top-level binding (M0: only names and ranges; scoring arrives in M1).
type NamedBinding = { Name: string; NameRange: range }

let private bindingName (SynBinding(headPat = pat)) =
    match pat with
    | SynPat.Named(ident = SynIdent(ident, _)) -> Some(ident.idText, ident.idRange)
    | SynPat.LongIdent(longDotId = SynLongIdent(id = ids)) ->
        ids |> List.tryLast |> Option.map (fun i -> i.idText, i.idRange)
    | _ -> None

let rec private declBindings (decls: SynModuleDecl list) =
    decls
    |> List.collect (fun decl ->
        match decl with
        | SynModuleDecl.Let(bindings = bindings) ->
            bindings
            |> List.choose bindingName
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
