/// Process and file helpers for integration tests.
module FSharp.CognitiveComplexity.IntegrationTests.Run

open System
open System.Diagnostics
open System.IO

let configuration =
#if DEBUG
    "Debug"
#else
    "Release"
#endif

let rec private findUp (dir: DirectoryInfo) =
    if isNull dir then
        failwith "repository root not found"
    elif File.Exists(Path.Combine(dir.FullName, "fsharp-cognitive-complexity.sln")) then
        dir.FullName
    else
        findUp dir.Parent

/// The repository root (the directory holding the solution).
let repoRoot = lazy (findUp (DirectoryInfo AppContext.BaseDirectory))

/// Runs a program without a shell, with extra environment variables; returns (exit code, stdout, stderr).
let runWith (env: (string * string) list) (workDir: string) (fileName: string) (args: string list) =
    let psi =
        ProcessStartInfo(fileName, WorkingDirectory = workDir, UseShellExecute = false)

    psi.RedirectStandardOutput <- true
    psi.RedirectStandardError <- true
    psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] <- "1"

    // Only a test turns this on, not the shell that runs the tests.
    psi.Environment.Remove "FCC_REPORT_FILES" |> ignore

    for k, v in env do
        psi.Environment[k] <- v

    for a in args do
        psi.ArgumentList.Add a

    use p = Process.Start psi
    let out = p.StandardOutput.ReadToEndAsync()
    let err = p.StandardError.ReadToEndAsync()

    if not (p.WaitForExit(TimeSpan.FromMinutes 10.0)) then
        p.Kill true
        failwithf "%s timed out" fileName

    p.ExitCode, out.Result, err.Result

/// Runs a program without a shell; returns (exit code, stdout, stderr).
let run workDir fileName args = runWith [] workDir fileName args

/// A temporary directory, deleted by `cleanup`.
let tempDir (prefix: string) =
    let d = Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}")
    Directory.CreateDirectory d |> ignore
    d

/// Deletes a directory tree, ignoring failures.
let cleanup (dir: string) =
    try
        Directory.Delete(dir, true)
    with _ ->
        ()

/// Packs the analyzer project (already built) and extracts its analyzers/dotnet/fs folder into
/// `target`; returns (nupkg path, analyzers folder).
let packAnalyzer (target: string) =
    let root = repoRoot.Value

    let project =
        Path.Combine(root, "src", "FSharp.CognitiveComplexity.Analyzers", "FSharp.CognitiveComplexity.Analyzers.fsproj")

    let feed = Path.Combine(target, "feed")

    let code, out, err =
        run root "dotnet" [ "pack"; project; "-c"; configuration; "--no-build"; "-o"; feed ]

    if code <> 0 then
        failwithf "pack failed: %s %s" out err

    let nupkg = Directory.GetFiles(feed, "*.nupkg") |> Array.exactlyOne
    let extracted = Path.Combine(target, "extracted")
    Compression.ZipFile.ExtractToDirectory(nupkg, extracted)
    nupkg, Path.Combine(extracted, "analyzers", "dotnet", "fs")

/// The analyzer, packed and extracted once per test run (packing in parallel would race on obj/);
/// the directory is deleted when the process exits.
let packedAnalyzer =
    lazy
        (let dir = tempDir "fcc-pack"
         System.AppDomain.CurrentDomain.ProcessExit.Add(fun _ -> cleanup dir)
         packAnalyzer dir)
