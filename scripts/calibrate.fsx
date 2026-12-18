// Calibration driver (plan M4). Not part of the test suite; CI never runs it. Needs network access.
//
//   dotnet fsi scripts/calibrate.fsx [judgements.txt]
//
// Clones the corpus at the pinned commits into a temporary directory, then runs the calibration tool
// (scripts/Calibrate; `dotnet fsi` cannot load this FCS version, ADR-011), which writes
// docs/calibration.md and the blinded pairs (pairs/pairs-1..3.md in the temporary directory, outside
// the repository). A judgements file has one line per pair: "<pair number> <A|B> <pair id>".

open System
open System.Diagnostics
open System.IO

/// The corpus, pinned (recorded 2026-12-18), with directories left out: Fantomas's formatter
/// snapshot inputs and demo fixtures are fragments, and tests/data holds copies of compiler code
/// (including an older copy of its own CodePrinter).
let corpus =
    [
        "Fantomas",
        "https://github.com/fsprojects/fantomas",
        "401a79d400563b26edb435ca94a22820ab0bbbfd",
        "src/Fantomas.Core.SnapshotTests/cases,tests/data,scripts/hero-video/fixture"
        "FsToolkit.ErrorHandling",
        "https://github.com/demystifyfp/FsToolkit.ErrorHandling",
        "d53b432427bcfa3e28a1eda6087796b7cff8345c",
        ""
        "Giraffe", "https://github.com/giraffe-fsharp/Giraffe", "9cc0ae3d3ad153eac29299bc42d0ba1974ded138", ""
        "FsCheck", "https://github.com/fscheck/FsCheck", "1ef52cfc65d5c318f5ee4da467df9087ad03e34c", ""
        "Argu", "https://github.com/fsprojects/Argu", "8dcad5bab1f49dd1eaac77ef9895daa0c9ca5744", ""
    ]

let run (dir: string) (file: string) (args: string list) =
    let psi =
        ProcessStartInfo(file, WorkingDirectory = dir, RedirectStandardOutput = (file = "git"))

    args |> List.iter psi.ArgumentList.Add
    use p = Process.Start psi

    let output =
        if psi.RedirectStandardOutput then
            p.StandardOutput.ReadToEnd().Trim()
        else
            ""

    p.WaitForExit()

    if p.ExitCode <> 0 then
        failwithf "%s %A failed (%d)" file args p.ExitCode

    output

/// Git with hooks, fsmonitor and the ext transport off, so a clone (or a directory planted where a
/// clone is expected) cannot run code.
let git dir args =
    let noHooks = if OperatingSystem.IsWindows() then "NUL" else "/dev/null"

    run
        dir
        "git"
        ([
            "-c"
            $"core.hooksPath={noHooks}"
            "-c"
            "core.fsmonitor=false"
            "-c"
            "protocol.ext.allow=never"
         ]
         @ args)

let root = Path.GetFullPath(Path.Combine(__SOURCE_DIRECTORY__, ".."))
let work = Path.Combine(Path.GetTempPath(), "fcc-calibration")
Directory.CreateDirectory work |> ignore

let repos =
    [
        for name, url, sha, excluded in corpus do
            let dir = Path.Combine(work, name)

            if not (Text.RegularExpressions.Regex.IsMatch(sha, "^[0-9a-f]{40}$")) then
                failwithf "%s: pin a full commit SHA" name

            if not (Directory.Exists(Path.Combine(dir, ".git"))) then
                git work [ "clone"; "--quiet"; "--filter=blob:none"; "--no-checkout"; "--"; url; name ]
                |> ignore

            // A reused directory must be a clone of the pinned repository.
            if git dir [ "config"; "--get"; "remote.origin.url" ] <> url then
                failwithf "%s: %s is not a clone of %s; delete it" name dir url

            git dir [ "-c"; "advice.detachedHead=false"; "checkout"; "--quiet"; "--detach"; sha ]
            |> ignore

            if git dir [ "rev-parse"; "HEAD" ] <> sha then
                failwithf "%s: HEAD is not %s" name sha

            $"{name}|{dir}|{url}|{sha}|{excluded}"
    ]

let judgements =
    match fsi.CommandLineArgs |> Array.tail with
    | [| path |] -> [ "--judgements"; Path.GetFullPath path ]
    | _ -> []

run
    root
    "dotnet"
    ([
        "run"
        "-c"
        "Release"
        "--project"
        "scripts/Calibrate"
        "--"
        "--out"
        Path.Combine(root, "docs", "calibration.md")
        "--pairs"
        Path.Combine(work, "pairs")
     ]
     @ judgements
     @ repos)
|> ignore
