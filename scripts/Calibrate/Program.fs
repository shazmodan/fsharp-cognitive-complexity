/// Calibration (plan M4): scores every .fs file of a pinned corpus and writes docs/calibration.md,
/// plus blinded pairs for the readability judgement. Repository content is data only.
module Calibrate.Program

open System
open System.IO
open FSharp.Compiler.CodeAnalysis
open FSharp.Compiler.Text
open FSharp.CognitiveComplexity

type Repo =
    {
        Name: string
        Dir: string
        Url: string
        Sha: string
        /// Repository-relative directories left out (formatter test inputs, copies of other code).
        Excluded: string list
    }

type Scored =
    {
        Repo: Repo
        File: string
        Name: string
        StartLine: int
        EndLine: int
        Score: int
        Incomplete: bool
        Depth: int
        Parameters: int
        Lines: int
    }

let private checker = FSharpChecker.Create()

let private skipped =
    set [ "bin"; "obj"; ".git"; "node_modules"; "paket-files"; "packages" ]

let rec private sourceFiles (repo: Repo) (dir: string) : string seq =
    seq {
        for f in Directory.EnumerateFiles(dir, "*.fs") |> Seq.sort do
            yield f

        for d in Directory.EnumerateDirectories dir |> Seq.sort do
            let relative = Path.GetRelativePath(repo.Dir, d).Replace('\\', '/')

            if
                not (skipped.Contains(Path.GetFileName d))
                && not (List.contains relative repo.Excluded)
            then
                yield! sourceFiles repo d
    }

let private scoreFile (repo: Repo) (path: string) : Scored list option =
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
        if Environment.GetEnvironmentVariable "FCC_DEBUG" = "1" then
            eprintfn
                "%s: %A"
                path
                (result.Diagnostics
                 |> Array.truncate 2
                 |> Array.map (fun d -> d.Severity, d.Message))

        None
    else
        let lines = text.Replace("\r\n", "\n").Split('\n')
        let code = Metrics.codeLines lines

        let isCode l =
            l >= 1 && l <= code.Length && code[l - 1]

        let relative = Path.GetRelativePath(repo.Dir, path).Replace('\\', '/')

        Units.units result.ParseTree
        |> List.map (fun u ->
            let score = Complexity.scoreUnit u

            {
                Repo = repo
                File = relative
                Name = u.Name
                StartLine = u.Range.StartLine
                EndLine = u.Range.EndLine
                Score = score.Total
                Incomplete = score.Incomplete
                Depth = MatchNesting.maxDepth u.Bodies |> Option.map fst |> Option.defaultValue 0
                Parameters = Metrics.parameterCount u
                Lines = Metrics.lineCount isCode u
            })
        |> Some

let private percentile (sorted: int array) (p: float) =
    if sorted.Length = 0 then
        0
    else
        sorted[min (sorted.Length - 1) (int (Math.Ceiling(p / 100.0 * float sorted.Length)) - 1 |> max 0)]

let private link (u: Scored) =
    $"{u.Repo.Url}/blob/{u.Repo.Sha}/{u.File}#L{u.StartLine}-L{u.EndLine}"

let private cell (s: string) =
    s.Replace("|", "\\|").Replace("`", "'").Replace("\r", " ").Replace("\n", " ")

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

/// 30 random pairs, score difference >= 5, both short enough to read (5..40 lines), no unit twice.
let private pairs (units: Scored list) =
    let rng = Random 20261218

    let eligible =
        units |> List.filter (fun u -> u.Lines >= 5 && u.Lines <= 40) |> List.toArray

    let used = Collections.Generic.HashSet<int>()
    let chosen = ResizeArray<Scored * Scored>()
    let mutable attempts = 0

    while chosen.Count < 30 && attempts < 1_000_000 do
        attempts <- attempts + 1
        let i = rng.Next eligible.Length
        let j = rng.Next eligible.Length

        if
            i <> j
            && not (used.Contains i)
            && not (used.Contains j)
            && abs (eligible[i].Score - eligible[j].Score) >= 5
        then
            used.Add i |> ignore
            used.Add j |> ignore
            // Random A/B order, so the higher score is not always first.
            chosen.Add(
                if rng.Next 2 = 0 then
                    eligible[i], eligible[j]
                else
                    eligible[j], eligible[i]
            )

    List.ofSeq chosen

[<EntryPoint>]
let main argv =
    let arg name =
        argv |> Array.tryFindIndex ((=) name) |> Option.map (fun i -> argv[i + 1])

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

    let out = (arg "--out").Value
    let pairsOut = (arg "--pairs").Value
    let judgements = arg "--judgements"
    let mutable failed = 0
    let mutable files = 0

    let units =
        [
            for repo in repos do
                for f in sourceFiles repo repo.Dir do
                    files <- files + 1

                    match scoreFile repo f with
                    | Some us -> yield! us
                    | None -> failed <- failed + 1
        ]

    let sortedBy f =
        units |> List.map f |> List.sort |> List.toArray

    let pairList = pairs units

    // The blinded pairs: code only, no scores, no repository names.
    let blinded =
        [
            "# Which is harder to understand, A or B?"
            ""
            for n, (a, b) in List.indexed pairList do
                $"## Pair {n + 1}"
                ""
                "### A"
                "```fsharp"
                codeOf a
                "```"
                ""
                "### B"
                "```fsharp"
                codeOf b
                "```"
                ""
        ]

    File.WriteAllLines(pairsOut, blinded)

    let answers =
        match judgements with
        | Some path ->
            File.ReadAllLines path
            |> Array.choose (fun l ->
                match l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) with
                | [| n; ab |] when ab = "A" || ab = "B" -> Some(int n, ab)
                | _ -> None)
            |> Map.ofArray
        | None -> Map.empty

    let rows =
        pairList
        |> List.mapi (fun n (a, b) ->
            let scoreSays = if a.Score > b.Score then "A" else "B"
            let judged = answers |> Map.tryFind (n + 1)
            n + 1, a, b, scoreSays, judged)

    let judged =
        rows |> List.choose (fun (_, _, _, s, j) -> j |> Option.map (fun j -> s = j))

    let agree = judged |> List.filter id |> List.length

    let distribution title (sorted: int array) (limit: int) =
        let over = sorted |> Array.filter (fun v -> v > limit) |> Array.length

        $"| {title} | {percentile sorted 50.0} | {percentile sorted 90.0} | {percentile sorted 95.0} | {percentile sorted 99.0} | {Array.max sorted} | {limit} | {over} ({100.0 * float over / float sorted.Length:F1} %%) |"

    let md =
        [
            "# Calibration"
            ""
            "Generated by `scripts/calibrate.fsx` (plan M4). Do not edit by hand; re-run the script."
            ""
            "## Corpus"
            ""
            "| Repository | Commit | Left out |"
            "|---|---|---|"
            for r in repos do
                let excluded = r.Excluded |> List.map (fun e -> $"`{e}`") |> String.concat ", "
                $"| [{r.Name}]({r.Url}) | `{r.Sha}` | {excluded} |"
            ""
            $"{files} `.fs` files, {failed} skipped for parse errors (no defines), {units.Length} units, {units |> List.filter (fun u -> u.Incomplete) |> List.length} incomplete scores."
            ""
            "## Distribution"
            ""
            "| Metric | p50 | p90 | p95 | p99 | max | default limit | units over the limit |"
            "|---|---|---|---|---|---|---|---|"
            distribution "FCC001 cognitive complexity" (sortedBy (fun u -> u.Score)) 15
            distribution
                "FCC001, units with any control flow (score > 0)"
                (units
                 |> List.map (fun u -> u.Score)
                 |> List.filter (fun v -> v > 0)
                 |> List.sort
                 |> List.toArray)
                15
            distribution "FCC002 match nesting depth" (sortedBy (fun u -> u.Depth)) 2
            distribution "FCC003 parameters" (sortedBy (fun u -> u.Parameters)) 5
            distribution "FCC004 lines" (sortedBy (fun u -> u.Lines)) 40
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
                $"| {n + 1} | {u.Score} | `{cell u.Name}` | {u.Repo.Name} | [{cell u.File}:{u.StartLine}]({link u}) |"
            ""
            "## Blinded readability judgement"
            ""
            "30 random pairs of units (5–40 code lines each, score difference ≥ 5, seed 20261218), shown as code only in random order to a reviewer who did not see the scores, asking which is harder to understand."
            ""
            if judged.IsEmpty then
                "Not judged yet."
            else
                $"**Agreement with the score ordering: {agree} of {judged.Length} ({100.0 * float agree / float judged.Length:F0} %%).**"
            ""
            "| Pair | A | B | Higher score | Judged harder | Agree |"
            "|---|---|---|---|---|---|"
            for n, a, b, s, j in rows do
                let j' = j |> Option.defaultValue "–"

                let ok =
                    j
                    |> Option.map (fun j -> if j = s then "yes" else "no")
                    |> Option.defaultValue "–"

                $"| {n} | [`{cell a.Name}`]({link a}) ({a.Score}) | [`{cell b.Name}`]({link b}) ({b.Score}) | {s} | {j'} | {ok} |"
        ]

    File.WriteAllLines(out, md)
    printfn $"{files} files, {failed} skipped, {units.Length} units; wrote {out} and {pairsOut}"
    0
