/// Diagnostic messages (plan §5). Their formats are a contract with the gate runner (plan §8):
/// changing one is a breaking change.
module FSharp.CognitiveComplexity.Analyzers.Messages

open System.Globalization
open System.Text
open FSharp.CognitiveComplexity.Complexity

/// Longest unit name shown in a message, in UTF-16 code units.
[<Literal>]
let MaxNameLength = 100

/// Characters outside the control/format categories that render as nothing (Hangul fillers, Khmer
/// inherent vowels, braille blank), which could make a name look empty. Best-effort (ADR-009).
let private invisibleLetters =
    set [ '\u115F'; '\u1160'; '\u3164'; '\uFFA0'; '\u17B4'; '\u17B5'; '\u2800' ]

/// A unit name made safe for one-line output: control, format (including bidi) and line/paragraph
/// separator characters, invisible letters and unpaired surrogates are removed, and long names are
/// truncated with `…`. Markdown and mention syntax is kept: consumers that render messages as
/// Markdown must escape them (ADR-009).
let displayName (name: string) =
    let sb = StringBuilder()
    let mutable i = 0

    while i < name.Length && sb.Length < MaxNameLength do
        let c = name[i]

        if
            System.Char.IsHighSurrogate c
            && i + 1 < name.Length
            && System.Char.IsLowSurrogate name[i + 1]
        then
            if sb.Length + 2 <= MaxNameLength then
                sb.Append(c).Append(name[i + 1]) |> ignore

            i <- i + 2
        else
            match System.Char.GetUnicodeCategory c with
            | UnicodeCategory.Control
            | UnicodeCategory.Format
            | UnicodeCategory.LineSeparator
            | UnicodeCategory.ParagraphSeparator
            | UnicodeCategory.Surrogate -> ()
            | _ when invisibleLetters.Contains c -> ()
            | _ -> sb.Append c |> ignore

            i <- i + 1

    if i < name.Length then
        sb.Append('…').ToString()
    else
        sb.ToString()

/// At most five contributions, largest first (ties in source order), as `+k construct at line l`.
let topContributors (contributions: Contribution list) =
    contributions
    |> List.mapi (fun i c -> i, c)
    |> List.sortBy (fun (i, c) -> -c.Increment, i)
    |> List.truncate 5
    |> List.map (fun (_, c) -> $"+{c.Increment} {c.Construct} at line {c.Range.StartLine}")
    |> String.concat "; "

/// FCC001: `Cognitive complexity of '<name>' is <value> (limit <limit>). Top contributors: …`
let fcc001 (name: string) (score: Score) (limit: int) =
    let head =
        $"Cognitive complexity of '{displayName name}' is {score.Total} (limit {limit})"

    match score.Contributions with
    | [] -> head
    | cs -> $"{head}. Top contributors: {topContributors cs}"

/// FCC001 for a unit nested too deeply to score completely. It starts with a different prefix so
/// that no §8 pattern can match it, whatever the name contains: the score is a lower bound.
let fcc001Incomplete (name: string) (score: Score) (limit: int) =
    $"Incomplete cognitive complexity: '{displayName name}' is nested too deeply to score completely; its score is at least {score.Total} (limit {limit})"

/// FCC001 for a file that could not be scored because of an internal error (the exception type).
let fcc001Failed (exceptionType: string) =
    $"Cognitive complexity could not be computed: internal error ({displayName exceptionType})"

/// FCC001 for a file whose declarations are nested too deeply to find its units.
let fcc001FileTooDeep =
    "Cognitive complexity could not be computed: declarations are nested too deeply"

/// FCC002: `Match nesting depth in '<name>' is <value> (limit <limit>) at line <l>`
let fcc002 (name: string) (depth: int) (limit: int) (line: int) =
    $"Match nesting depth in '{displayName name}' is {depth} (limit {limit}) at line {line}"

/// FCC003: `'<name>' has <value> parameters (limit <limit>); consider grouping them in a record`
let fcc003 (name: string) (count: int) (limit: int) =
    $"'{displayName name}' has {count} parameters (limit {limit}); consider grouping them in a record"

/// FCC004: `'<name>' is <value> lines long (limit <limit>)`
let fcc004 (name: string) (lines: int) (limit: int) =
    $"'{displayName name}' is {lines} lines long (limit {limit})"

/// Info for a rejected `fcc.json` (the reason may quote keys from the file, so it is sanitized).
let configInvalid (path: string) (reason: string) =
    let shown (s: string) =
        let d = displayName s
        if d.Length > 0 then d else "?"

    $"Invalid {Config.FileName} ({shown path}): {shown reason}; using default settings"

/// Info for an analyzed file, with its full path as the host gave it. It is not cleaned like a name in the other
/// messages: a tool compares it with the files on the disk.
let analyzedFile (path: string) = $"Analyzed file: {path}"
