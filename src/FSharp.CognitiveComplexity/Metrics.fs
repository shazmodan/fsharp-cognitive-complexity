/// FCC003 parameter counts and FCC004 line counts of units.
module FSharp.CognitiveComplexity.Metrics

open FSharp.Compiler.Syntax
open FSharp.Compiler.Tokenization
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

/// Which lines of a file hold code, from one pass of the F# tokenizer: a line holds code when it
/// starts inside a string literal or has a token that is not whitespace or a comment. Lines of an
/// inactive `#if` branch (the tokenizer knows no defines, and the project may define the symbol)
/// count when they are not blank or a directive. Linear in the size of the file. Index 0 is line 1.
let codeLines (lines: string array) : bool array =
    let tokenizer = FSharpSourceTokenizer([], Some "Analyzed.fs", None)
    let mutable state = FSharpTokenizerLexState.Initial

    lines
    |> Array.map (fun line ->
        let insideString =
            match FSharpLineTokenizer.ColorStateOfLexState state with
            | FSharpTokenizerColorState.String
            | FSharpTokenizerColorState.VerbatimString
            | FSharpTokenizerColorState.TripleQuoteString -> true
            | FSharpTokenizerColorState.IfDefSkip ->
                let trimmed = line.Trim()
                trimmed.Length > 0 && not (trimmed.StartsWith "#")
            | _ -> false

        let lineTokenizer = tokenizer.CreateLineTokenizer line
        let mutable code = insideString
        let mutable go = true

        while go do
            match lineTokenizer.ScanToken state with
            | Some token, next ->
                state <- next

                match token.CharClass with
                | FSharpTokenCharKind.WhiteSpace
                | FSharpTokenCharKind.LineComment
                | FSharpTokenCharKind.Comment -> ()
                | _ -> code <- true
            | None, next ->
                state <- next
                go <- false

        code)

/// FCC004: the lines of a unit, from its first line (its head) to its last, that hold code
/// (`isCode` is 1-based; see `codeLines`).
let lineCount (isCode: int -> bool) (u: CodeUnit) =
    let mutable count = 0

    for line in u.Range.StartLine .. u.Range.EndLine do
        if isCode line then
            count <- count + 1

    count
