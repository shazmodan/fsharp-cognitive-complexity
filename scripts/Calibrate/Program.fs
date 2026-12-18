/// Calibration (plan M4, ADR-011): scores every .fs file of a pinned corpus and writes
/// docs/calibration.md, plus blinded pairs for the readability judgement. Repository content is
/// data only: it is parsed, never built or run.
module Calibrate.Program

open System
open System.IO
open System.Security.Cryptography
open System.Text
open System.Text.RegularExpressions
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Analyzers

type Repo =
    {
        Name: string
        Dir: string
        Url: string
        Sha: string
        /// Repository-relative directories left out of the calibration (reported separately).
        Excluded: string list
    }

type Scored =
    {
        Repo: Repo
        File: string
        Excluded: bool
        Name: string
        StartLine: int
        EndLine: int
        Score: int
        Depth: int
        Parameters: int
        Lines: int
    }

let private checker = FSharpChecker.Create()

let private skipped =
    set [ "bin"; "obj"; ".git"; "node_modules"; "paket-files"; "packages" ]

/// File names used in links and tables are limited to plain characters.
let private plainPath = Regex(@"^[A-Za-z0-9._/+-]+$")

let private isLink (path: string) =
    File.GetAttributes(path).HasFlag FileAttributes.ReparsePoint

let private relative (repo: Repo) (path: string) =
    Path.GetRelativePath(repo.Dir, path).Replace('\\', '/')

/// .fs files under a repository, never through links, each with whether it is in an excluded directory.
let rec private sourceFiles (repo: Repo) (dir: string) (excluded: bool) : (string * bool) seq =
    seq {
        for f in
            Directory.EnumerateFiles(dir, "*.fs")
            |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b)) do
            if not (isLink f) then
                yield f, excluded

        for d in
            Directory.EnumerateDirectories dir
            |> Seq.sortWith (fun a b -> String.CompareOrdinal(a, b)) do
            if not (skipped.Contains(Path.GetFileName d)) && not (isLink d) then
                yield! sourceFiles repo d (excluded || List.contains (relative repo d) repo.Excluded)
    }

let private scoreFile (repo: Repo) (path: string) (excluded: bool) : Scored list option =
    let text = File.ReadAllText path

    // Parsed as the last file of an application, so a script-like Program.fs needs no module header.
    let options =
        { FSharpParsingOptions.Default with
            SourceFiles = [| path |]
            IsExe = true
        }

    let result =
        checker.ParseFile(path, SourceText.ofString text, options)
        |> Async.RunSynchronously

    if result.ParseHadErrors then
        None
    else
        let lines = text.Replace("\r\n", "\n").Split('\n')
        let code = Metrics.codeLines lines

        let isCode l =
            l >= 1 && l <= code.Length && code[l - 1]

        Units.units result.ParseTree
        |> List.map (fun u ->
            {
                Repo = repo
                File = relative repo path
                Excluded = excluded
                Name = u.Name
                StartLine = u.Range.StartLine
                EndLine = u.Range.EndLine
                Score = (Complexity.scoreUnit u).Total
                Depth = MatchNesting.maxDepth u.Bodies |> Option.map fst |> Option.defaultValue 0
                Parameters = Metrics.parameterCount u
                Lines = Metrics.lineCount isCode u
            })
        |> Some

/// Nearest-rank percentile.
let private percentile (sorted: int array) (p: float) =
    if sorted.Length = 0 then
        0
    else
        sorted[(int (Math.Ceiling(p / 100.0 * float sorted.Length)) - 1)
               |> max 0
               |> min (sorted.Length - 1)]

let private link (u: Scored) =
    let path = u.File.Split('/') |> Array.map Uri.EscapeDataString |> String.concat "/"
    $"{u.Repo.Url}/blob/{u.Repo.Sha}/{path}#L{u.StartLine}-L{u.EndLine}"

/// Text for a Markdown table cell or link text: no markup, no line breaks.
let private text (s: string) =
    let s = Regex.Replace(s, @"[\r\n\t]", " ")
    Regex.Replace(s, @"([\\`*_{}\[\]()<>#+!|&~])", @"\$1")

let private codeOf (u: Scored) =
    let lines =
        File.ReadAllLines(Path.Combine(u.Repo.Dir, u.File))[u.StartLine - 1 .. u.EndLine - 1]

    let indent =
        lines
        |> Array.filter (fun l -> l.Trim() <> "")
        |> Array.map (fun l -> l.Length - l.TrimStart().Length)
        |> Array.fold min Int32.MaxValue

    lines
    |> Array.map (fun l ->
        if l.Length >= indent then
            l.Substring indent
        else
            l.TrimStart())
    |> String.concat "\n"

/// A code fence longer than any run of backticks in the code.
let private fence (code: string) =
    let longest =
        Regex.Matches(code, "`+") |> Seq.map (fun m -> m.Length) |> Seq.fold max 0

    String.replicate (max 3 (longest + 1)) "`"

let private pairId (a: string) (b: string) =
    SHA256.HashData(Encoding.UTF8.GetBytes(a + "\n\u0000\n" + b))
    |> Convert.ToHexString
    |> fun h -> h.Substring(0, 8).ToLowerInvariant()

/// Bands of the higher score in a pair; 10 pairs each.
let bands = [ "5–14", 5, 14; "15–29", 15, 29; "30 and more", 30, Int32.MaxValue ]

let private isTest (u: Scored) =
    u.File.Contains("test", StringComparison.OrdinalIgnoreCase)

/// Stratified pairs: per band of the higher score, 10 pairs of distinct units from maintained, non-test
/// code, each with 5–80 code lines and a score of at least 1, differing by at least 5. Shuffled, with
/// random A/B order. Returns (band, A, B).
let private pairs (units: Scored list) =
    let rng = Random 20261218

    let eligible =
        units
        |> List.filter (fun u ->
            not u.Excluded
            && not (isTest u)
            && u.Score >= 1
            && u.Lines >= 5
            && u.Lines <= 80)
        |> List.toArray

    let used = Collections.Generic.HashSet<Scored>(HashIdentity.Reference)

    let chosen =
        [
            for band, low, high in bands do
                let higher = eligible |> Array.filter (fun u -> u.Score >= low && u.Score <= high)

                let mutable count = 0
                let mutable attempts = 0

                while count < 10 && attempts < 100_000 && higher.Length > 0 do
                    attempts <- attempts + 1
                    let h = higher[rng.Next higher.Length]
                    let l = eligible[rng.Next eligible.Length]

                    if h.Score - l.Score >= 5 && not (used.Contains h) && not (used.Contains l) then
                        used.Add h |> ignore
                        used.Add l |> ignore
                        count <- count + 1
                        yield (band, (if rng.Next 2 = 0 then (h, l) else (l, h)))
        ]

    chosen |> List.sortBy (fun _ -> rng.Next())

[<EntryPoint>]
let main argv =
    let arg name =
        match argv |> Array.tryFindIndex ((=) name) with
        | Some i when i + 1 < argv.Length -> Some argv[i + 1]
        | _ -> None

    let required name =
        arg name |> Option.defaultWith (fun () -> failwithf "missing %s" name)

    let repos =
        argv
        |> Array.choose (fun a ->
            match a.Split('|') with
            | [| name; dir; url; sha; excluded |] ->
                Some
                    {
                        Name = name
                        Dir = dir
                        Url = url
                        Sha = sha
                        Excluded = excluded.Split(',', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray
                    }
            | _ -> None)
        |> List.ofArray

    let out = required "--out"
    let pairsDir = required "--pairs"
    let judgements = arg "--judgements"
    let defaults = Config.defaults
    let mutable failed = 0
    let mutable odd = 0
    let mutable files = 0

    let all =
        [
            for repo in repos do
                for f, excluded in sourceFiles repo repo.Dir false do
                    if not (plainPath.IsMatch(relative repo f)) then
                        odd <- odd + 1
                    else
                        if not excluded then
                            files <- files + 1

                        match scoreFile repo f excluded with
                        | Some us -> yield! us
                        | None ->
                            if not excluded then
                                failed <- failed + 1
        ]

    let units = all |> List.filter (fun u -> not u.Excluded)
    let pairList = pairs units

    let withIds =
        pairList
        |> List.mapi (fun n (band, (a, b)) ->
            let ca, cb = codeOf a, codeOf b
            n + 1, band, a, b, ca, cb, pairId ca cb)

    // The blinded pairs, in three files of 10: code only, no scores, no repository names.
    Directory.CreateDirectory pairsDir |> ignore

    for part, chunk in withIds |> List.chunkBySize 10 |> List.indexed do
        let lines =
            [
                "# Which is harder to understand, A or B?"
                ""
                for n, _, _, _, ca, cb, id in chunk do
                    $"## Pair {n} (id {id})"
                    ""
                    "### A"
                    fence ca + "fsharp"
                    ca
                    fence ca
                    ""
                    "### B"
                    fence cb + "fsharp"
                    cb
                    fence cb
                    ""
            ]

        File.WriteAllLines(Path.Combine(pairsDir, $"pairs-{part + 1}.md"), lines)

    // Judgements: "<pair> <A|B> <id>"; the id ties each answer to the exact pair that was judged.
    let answers =
        match judgements with
        | None -> Map.empty
        | Some path ->
            let ids = withIds |> List.map (fun (n, _, _, _, _, _, id) -> n, id) |> Map.ofList

            File.ReadAllLines path
            |> Array.filter (fun l -> l.Trim() <> "")
            |> Array.map (fun l ->
                match l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) with
                | [| n; ab; id |] when (ab = "A" || ab = "B") && Map.tryFind (int n) ids = Some id -> int n, ab
                | _ -> failwithf "judgement '%s' does not match the current pairs" l)
            |> Map.ofArray

    let rows =
        withIds
        |> List.map (fun (n, band, a, b, _, _, _) ->
            let scoreSays = if a.Score > b.Score then "A" else "B"
            n, band, a, b, scoreSays, Map.tryFind n answers)

    let agreement (rs: (int * string * Scored * Scored * string * string option) list) =
        let judged = rs |> List.choose (fun (_, _, _, _, s, j) -> j |> Option.map ((=) s))
        let agree = judged |> List.filter id |> List.length

        if judged.IsEmpty then
            "–"
        else
            $"{agree} of {judged.Length} ({100.0 * float agree / float judged.Length:F0} %%)"

    let share (values: int list) limit =
        let over = values |> List.filter (fun v -> v > limit) |> List.length

        if values.IsEmpty then
            "–"
        else
            $"{over} ({100.0 * float over / float values.Length:F1} %%)"

    let distribution title (values: int list) (limit: int) =
        let sorted = values |> List.sort |> List.toArray

        $"| {title} | {percentile sorted 50.0} | {percentile sorted 90.0} | {percentile sorted 95.0} | {percentile sorted 99.0} | {Array.max sorted} | {limit} | {share values limit} |"

    let scores = units |> List.map (fun u -> u.Score)
    let withFlow = scores |> List.filter (fun s -> s > 0)

    let md =
        [
            "# Calibration"
            ""
            "Generated by `scripts/calibrate.fsx` (plan M4, ADR-011). Do not edit by hand; re-run the script."
            ""
            "## Corpus"
            ""
            "| Repository | Commit | Left out |"
            "|---|---|---|"
            for r in repos do
                let excluded = r.Excluded |> List.map (fun e -> $"`{e}`") |> String.concat ", "
                $"| [{text r.Name}]({r.Url}) | `{r.Sha}` | {excluded} |"
            ""
            $"{files} `.fs` files, {failed} skipped for parse errors (parsed with no defines), {odd} skipped for unusual file names, {units.Length} units."
            ""
            "## Distribution"
            ""
            "| Metric | p50 | p90 | p95 | p99 | max | default limit | units over the limit |"
            "|---|---|---|---|---|---|---|---|"
            distribution "FCC001 cognitive complexity" scores defaults.Fcc001.Limit
            distribution "FCC001, units with any control flow (score > 0)" withFlow defaults.Fcc001.Limit
            distribution "FCC002 match nesting depth" (units |> List.map (fun u -> u.Depth)) defaults.Fcc002.Limit
            distribution "FCC003 parameters" (units |> List.map (fun u -> u.Parameters)) defaults.Fcc003.Limit
            distribution "FCC004 lines" (units |> List.map (fun u -> u.Lines)) defaults.Fcc004.Limit
            ""
            "## FCC001 limits and the share of units they flag"
            ""
            "| Limit | All units | Units with control flow | Including the left-out directories |"
            "|---|---|---|---|"
            for limit in [ 5; 6; 7; 8; 9; 10; 12; 15; 20 ] do
                $"| {limit} | {share scores limit} | {share withFlow limit} | {share (all |> List.map (fun u -> u.Score)) limit} |"
            ""
            $"Including the left-out directories there are {all.Length} units ({all.Length - units.Length} more)."
            ""
            "## Top 20 units by cognitive complexity"
            ""
            "| # | Score | Unit | Repository | Location |"
            "|---|---|---|---|---|"
            for n, u in
                units
                |> List.sortByDescending (fun u -> u.Score)
                |> List.truncate 20
                |> List.indexed do
                $"| {n + 1} | {u.Score} | {text u.Name} | {text u.Repo.Name} | [{text u.File}:{u.StartLine}]({link u}) |"
            ""
            "## Blinded readability judgement"
            ""
            "30 pairs, stratified: 10 per band of the higher score (5–14, 15–29, 30 and more). Both units come from maintained, non-test code (no path containing \"test\"), have 5–80 code lines and score at least 1, and differ by at least 5 (seed 20261218). Each pair was shown as code only, in random A/B order, in three batches of 10, to a reviewer agent that did not see the scores, asking which is harder to understand."
            ""
            "The lower unit of a pair is drawn from all eligible units, so most pairs differ widely: the result supports the ordering of clearly different units more than decisions close to the limit."
            ""
            "Limits: the code keeps its names, so names and style are visible; the reviewer is an AI agent, not a panel of developers (told that the code is data, but comments in it could still sway it); 30 pairs give a wide margin of error (±15 percentage points at 95 %)."
            ""
            if answers.IsEmpty then
                "Not judged yet. Per-pair scores are written only after the judgement."
            else
                $"**Agreement with the score ordering: {agreement rows}.**"
                ""
                "| Band of the higher score | Agreement |"
                "|---|---|"

                for band, _, _ in bands do
                    $"| {band} | {agreement (rows |> List.filter (fun (_, b, _, _, _, _) -> b = band))} |"

                ""
                "| Pair | Band | A | B | Higher score | Judged harder | Agree |"
                "|---|---|---|---|---|---|---|"

                for n, band, a, b, s, j in rows do
                    let j' = j |> Option.defaultValue "–"

                    let ok =
                        j
                        |> Option.map (fun j -> if j = s then "yes" else "no")
                        |> Option.defaultValue "–"

                    $"| {n} | {band} | [{text a.Name}]({link a}) ({a.Score}) | [{text b.Name}]({link b}) ({b.Score}) | {s} | {j'} | {ok} |"
        ]

    File.WriteAllLines(out, md)
    printfn $"{files} files, {failed} skipped, {units.Length} units; wrote {out} and the pairs in {pairsDir}"
    0
