module FSharp.CognitiveComplexity.IntegrationTests.CliTests

open System.IO
open System.Text.Json
open Expecto
open FSharp.CognitiveComplexity.IntegrationTests.Run

[<Tests>]
let tests =
    testList
        "fsharp-analyzers CLI"
        [
            testCase "the packed analyzer reports one diagnostic on the Hello fixture and writes SARIF"
            <| fun () ->
                let root = repoRoot.Value
                let temp = tempDir "fcc-it"

                try
                    let nupkg, analyzers = packAnalyzer temp

                    // Package layout: analyzer + its library, nothing under lib/.
                    let entries =
                        use zip = Compression.ZipFile.OpenRead nupkg
                        zip.Entries |> Seq.map (fun e -> e.FullName) |> List.ofSeq

                    Expect.contains
                        entries
                        "analyzers/dotnet/fs/FSharp.CognitiveComplexity.Analyzers.dll"
                        "analyzer dll"

                    Expect.contains entries "analyzers/dotnet/fs/FSharp.CognitiveComplexity.dll" "library dll"
                    Expect.isFalse (entries |> List.exists (fun e -> e.StartsWith "lib/")) "no lib assets"

                    let fixture = Path.Combine(root, "tests", "fixtures", "Hello", "Hello.fsproj")
                    let code, out, err = run root "dotnet" [ "restore"; fixture ]
                    Expect.equal code 0 $"restore: {out} {err}"

                    let sarif = Path.Combine(temp, "hello.sarif")

                    let code, out, err =
                        run
                            root
                            "dotnet"
                            [
                                "fsharp-analyzers"
                                "--project"
                                fixture
                                "--analyzers-path"
                                analyzers
                                "--report"
                                sarif
                                "--verbosity"
                                "d"
                            ]

                    Expect.isTrue (code = 0 || code = 1) $"fsharp-analyzers exit {code}: {out} {err}"
                    Expect.isTrue (File.Exists sarif) $"SARIF written: {out} {err}"

                    use doc = JsonDocument.Parse(File.ReadAllText sarif)

                    let results =
                        [
                            for run in doc.RootElement.GetProperty("runs").EnumerateArray() do
                                for r in run.GetProperty("results").EnumerateArray() -> r
                        ]

                    match results with
                    | [ r ] ->
                        Expect.equal (r.GetProperty("ruleId").GetString()) "FCC000" "rule"

                        let region =
                            r.GetProperty("locations").[0].GetProperty("physicalLocation").GetProperty("region")

                        Expect.equal (region.GetProperty("startLine").GetInt32()) 5 "line"
                        Expect.equal (region.GetProperty("startColumn").GetInt32()) 5 "column (1-based)"
                    | other -> failtestf "expected exactly one result, got %d: %s" other.Length (File.ReadAllText sarif)
                finally
                    cleanup temp
        ]
