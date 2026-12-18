/// FCC003 parameter counts and FCC004 line counts of units.
module FSharp.CognitiveComplexity.Metrics

open FSharp.Compiler.Syntax
open FSharp.Compiler.SyntaxTrivia
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity.Units

/// Parameters declared by one argument pattern: each tuple element counts, `()` counts 0.
let private patternParameters (pat: SynPat) =
    let pending = System.Collections.Generic.Stack<SynPat>()
    pending.Push pat
    let mutable count = 0

    while pending.Count > 0 do
        match pending.Pop() with
        | SynPat.Paren(pat = p)
        | SynPat.Typed(pat = p)
        | SynPat.Attrib(pat = p) -> pending.Push p
        | SynPat.Tuple(elementPats = ps) ->
            for p in ps do
                pending.Push p
        | SynPat.Const(constant = SynConst.Unit) -> ()
        | _ -> count <- count + 1

    count

/// Parameters of a binding: all curried groups (the self identifier of a member is not an argument).
let private bindingParameters (SynBinding(headPat = pat)) =
    let rec argPats pat =
        match pat with
        | SynPat.LongIdent(argPats = SynArgPats.Pats ps) -> ps |> List.sumBy patternParameters
        | SynPat.LongIdent(argPats = SynArgPats.NamePatPairs(pats = pairs)) -> pairs.Length
        | SynPat.Typed(pat = p)
        | SynPat.Attrib(pat = p) -> argPats p
        | _ -> 0

    argPats pat

/// FCC003: the parameters of a unit (a property counts its accessor with the most parameters).
let parameterCount (u: CodeUnit) =
    match u.Bindings with
    | [] -> 0
    | bs -> bs |> List.map bindingParameters |> List.max

/// The comments of a parsed file.
let comments (input: ParsedInput) : CommentTrivia list =
    match input with
    | ParsedInput.ImplFile(ParsedImplFileInput(trivia = trivia)) -> trivia.CodeComments
    | ParsedInput.SigFile(ParsedSigFileInput(trivia = trivia)) -> trivia.CodeComments

let private stringRanges (u: CodeUnit) =
    let ranges = ResizeArray<range>()

    u.Bodies
    |> Syntax.iterExprs (fun e ->
        match e with
        | SynExpr.Const(constant = SynConst.String _; range = r)
        | SynExpr.InterpolatedString(range = r) when r.EndLine > r.StartLine -> ranges.Add r
        | _ -> ())

    ranges

/// FCC004: the lines of a unit (from its first to its last line) that are not blank and not
/// comment-only. Lines inside a multi-line string always count. `getLine` returns 1-based lines.
let lineCount (getLine: int -> string) (fileComments: CommentTrivia list) (u: CodeUnit) =
    let first, last = u.Range.StartLine, u.Range.EndLine

    let commentRanges =
        fileComments
        |> List.map (fun c ->
            match c with
            | CommentTrivia.LineComment r
            | CommentTrivia.BlockComment r -> r)
        |> List.filter (fun r -> r.EndLine >= first && r.StartLine <= last)

    let strings = stringRanges u

    let inComment line col =
        commentRanges
        |> List.exists (fun r ->
            (r.StartLine < line || (r.StartLine = line && r.StartColumn <= col))
            && (r.EndLine > line || (r.EndLine = line && col < r.EndColumn)))

    let isCode line =
        if strings.Exists(fun r -> r.StartLine < line && line <= r.EndLine) then
            true
        else
            let text = getLine line
            let mutable code = false
            let mutable col = 0

            while not code && col < text.Length do
                if not (System.Char.IsWhiteSpace text[col]) && not (inComment line col) then
                    code <- true

                col <- col + 1

            code

    seq { first..last } |> Seq.filter isCode |> Seq.length
