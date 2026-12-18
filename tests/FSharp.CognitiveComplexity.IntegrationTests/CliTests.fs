module FSharp.CognitiveComplexity.IntegrationTests.CliTests

open System.IO
open System.Text.Json
open System.Text.RegularExpressions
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
                    let nupkg, analyzers = packedAnalyzer.Value

                    // Package layout (ADR-003): exactly the analyzer and its library under analyzers/,
                    // nothing under lib/, and no package dependencies.
                    let entries, nuspec =
                        use zip = Compression.ZipFile.OpenRead nupkg
                        let names = zip.Entries |> Seq.map (fun e -> e.FullName) |> List.ofSeq
                        let spec = zip.Entries |> Seq.find (fun e -> e.FullName.EndsWith ".nuspec")
                        use reader = new StreamReader(spec.Open())
                        names, reader.ReadToEnd()

                    Expect.equal
                        (entries |> List.filter (fun e -> e.StartsWith "analyzers/") |> List.sort)
                        [
                            "analyzers/dotnet/fs/FSharp.CognitiveComplexity.Analyzers.dll"
                            "analyzers/dotnet/fs/FSharp.CognitiveComplexity.dll"
                        ]
                        "analyzer assets"

                    Expect.isFalse (entries |> List.exists (fun e -> e.StartsWith "lib/")) "no lib assets"
                    Expect.isFalse (nuspec.Contains "<dependency") $"no package dependencies: {nuspec}"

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

                    // The CLI exits 0 when analyzers report only warnings (it fails only on errors or analyzer crashes).
                    Expect.equal code 0 $"fsharp-analyzers exit {code}: {out} {err}"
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

                        let location = r.GetProperty("locations").[0].GetProperty("physicalLocation")
                        let region = location.GetProperty("region")

                        Expect.equal
                            (location.GetProperty("artifactLocation").GetProperty("uri").GetString())
                            "tests/fixtures/Hello/Library.fs"
                            "uri"

                        let get (name: string) = region.GetProperty(name).GetInt32()

                        Expect.equal
                            (get "startLine", get "startColumn", get "endLine", get "endColumn")
                            (5, 5, 5, 9)
                            "region of `todo` (1-based columns)"
                    | other -> failtestf "expected exactly one result, got %d: %s" other.Length (File.ReadAllText sarif)
                finally
                    cleanup temp

            testCase "the packed analyzer reports exactly one FCC001 on the Complexity fixture"
            <| fun () ->
                let root = repoRoot.Value
                let temp = tempDir "fcc-it"

                try
                    let _, analyzers = packedAnalyzer.Value

                    let fixture =
                        Path.Combine(root, "tests", "fixtures", "Complexity", "Complexity.fsproj")

                    let code, out, err = run root "dotnet" [ "restore"; fixture ]
                    Expect.equal code 0 $"restore: {out} {err}"
                    let sarif = Path.Combine(temp, "complexity.sarif")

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
                            ]

                    Expect.equal code 0 $"fsharp-analyzers exit {code}: {out} {err}"
                    use doc = JsonDocument.Parse(File.ReadAllText sarif)

                    let results =
                        [
                            for run in doc.RootElement.GetProperty("runs").EnumerateArray() do
                                for r in run.GetProperty("results").EnumerateArray() -> r
                        ]

                    match results with
                    | [ r ] ->
                        Expect.equal (r.GetProperty("ruleId").GetString()) "FCC001" "rule"
                        let message = r.GetProperty("message").GetProperty("text").GetString()

                        Expect.isTrue
                            (Regex.IsMatch(message, @"^Cognitive complexity of '(.+)' is (\d+) \(limit (\d+)\)"))
                            $"§8 pattern: {message}"

                        Expect.stringStarts message "Cognitive complexity of 'f16' is 16 (limit 15)" "f16"

                        let region =
                            r.GetProperty("locations").[0].GetProperty("physicalLocation").GetProperty("region")

                        let get (name: string) = region.GetProperty(name).GetInt32()

                        Expect.equal
                            (get "startLine", get "startColumn", get "endLine", get "endColumn")
                            (37, 5, 37, 8)
                            "the name f16 (1-based columns)"
                    | other -> failtestf "expected exactly one result, got %d: %s" other.Length (File.ReadAllText sarif)
                finally
                    cleanup temp
        ]
