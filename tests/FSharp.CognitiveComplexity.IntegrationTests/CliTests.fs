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
            testCase "the packed analyzer reports nothing on the clean Hello fixture and writes SARIF"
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

                    Expect.isEmpty results $"no diagnostics: {File.ReadAllText sarif}"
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

                        Expect.stringStarts message "Cognitive complexity of 'f7' is 7 (limit 6)" "f7"

                        let location = r.GetProperty("locations").[0].GetProperty("physicalLocation")
                        let region = location.GetProperty("region")

                        Expect.equal
                            (location.GetProperty("artifactLocation").GetProperty("uri").GetString())
                            "tests/fixtures/Complexity/Library.fs"
                            "uri"

                        let get (name: string) = region.GetProperty(name).GetInt32()

                        Expect.equal
                            (get "startLine", get "startColumn", get "endLine", get "endColumn")
                            (19, 5, 19, 7)
                            "the name f7 (1-based columns)"
                    | other -> failtestf "expected exactly one result, got %d: %s" other.Length (File.ReadAllText sarif)
                finally
                    cleanup temp

            testCase
                "clean machine: the package installs from a local feed into a fresh project and reports FCC001 with SARIF"
            <| fun () ->
                let root = repoRoot.Value
                let temp = tempDir "fcc-clean"

                try
                    let nupkg, _ = packedAnalyzer.Value
                    let feed = Path.GetDirectoryName nupkg
                    let id = "FSharp.CognitiveComplexity.Analyzers"
                    let version = Path.GetFileNameWithoutExtension(nupkg).Substring(id.Length + 1)
                    let project = Path.Combine(temp, "Fresh")
                    let packages = Path.Combine(temp, "packages")
                    Directory.CreateDirectory project |> ignore
                    // Isolation: no MSBuild props from above, and a .git so no fcc.json above is read.
                    Directory.CreateDirectory(Path.Combine(temp, ".git")) |> ignore
                    File.WriteAllText(Path.Combine(temp, "Directory.Build.props"), "<Project />")
                    File.WriteAllText(Path.Combine(temp, "Directory.Build.targets"), "<Project />")
                    File.WriteAllText(Path.Combine(temp, "Directory.Packages.props"), "<Project />")
                    let nugetConfig = Path.Combine(temp, "nuget.config")
                    let xmlFeed = System.Security.SecurityElement.Escape feed

                    // An empty package cache and only two sources: the local feed and nuget.org.
                    File.WriteAllText(
                        nugetConfig,
                        $"""<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="{xmlFeed}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="{id}" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"""
                    )

                    File.WriteAllText(
                        Path.Combine(project, "Fresh.fsproj"),
                        $"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup><Compile Include="Library.fs" /></ItemGroup>
  <ItemGroup><PackageReference Include="{id}" Version="{version}" PrivateAssets="all" /></ItemGroup>
</Project>
"""
                    )

                    File.Copy(
                        Path.Combine(root, "tests", "fixtures", "Complexity", "Library.fs"),
                        Path.Combine(project, "Library.fs")
                    )

                    let env =
                        [
                            "NUGET_PACKAGES", packages
                            "NUGET_HTTP_CACHE_PATH", Path.Combine(temp, "http-cache")
                        ]

                    let fsproj = Path.Combine(project, "Fresh.fsproj")

                    // --configfile: only this nuget.config, no user- or machine-level settings.
                    let code, out, err =
                        runWith env project "dotnet" [ "restore"; fsproj; "--configfile"; nugetConfig ]

                    Expect.equal code 0 $"restore: {out} {err}"

                    let analyzers =
                        Path.Combine(
                            packages,
                            id.ToLowerInvariant(),
                            version.ToLowerInvariant(),
                            "analyzers",
                            "dotnet",
                            "fs"
                        )

                    Expect.isTrue (Directory.Exists analyzers) $"installed analyzer folder {analyzers}"

                    // The package came from the local feed, not from nuget.org.
                    use metadata =
                        JsonDocument.Parse(
                            File.ReadAllText(
                                Path.Combine(
                                    packages,
                                    id.ToLowerInvariant(),
                                    version.ToLowerInvariant(),
                                    ".nupkg.metadata"
                                )
                            )
                        )

                    Expect.equal
                        (Path.GetFullPath(metadata.RootElement.GetProperty("source").GetString()).TrimEnd('\\', '/'))
                        (Path.GetFullPath(feed).TrimEnd('\\', '/'))
                        "restored from the local feed"

                    let sarif = Path.Combine(temp, "fresh.sarif")

                    let code, out, err =
                        runWith
                            env
                            root
                            "dotnet"
                            [
                                "fsharp-analyzers"
                                "--project"
                                fsproj
                                "--analyzers-path"
                                analyzers
                                "--report"
                                sarif
                            ]

                    Expect.equal code 0 $"fsharp-analyzers exit {code}: {out} {err}"
                    use doc = JsonDocument.Parse(File.ReadAllText sarif)

                    let rules =
                        [
                            for run in doc.RootElement.GetProperty("runs").EnumerateArray() do
                                for r in run.GetProperty("results").EnumerateArray() ->
                                    r.GetProperty("ruleId").GetString()
                        ]

                    Expect.equal rules [ "FCC001" ] $"one FCC001 for f7: {File.ReadAllText sarif}"
                finally
                    cleanup temp

            testCase "with FCC_REPORT_FILES=1 the SARIF file names each file that was analyzed, and no other"
            <| fun () ->
                let root = repoRoot.Value
                // The path of the temporary directory can have a link or a short name in it.
                let temp = tempDir "fcc-files"

                try
                    let _, analyzers = packedAnalyzer.Value

                    let write (name: string) (text: string) =
                        File.WriteAllText(Path.Combine(temp, name), text)

                    write "Directory.Build.props" "<Project />"
                    write "Directory.Build.targets" "<Project />"
                    write "Directory.Packages.props" "<Project />"
                    write "Åł(1)◙.fs" "module Names\nlet a = 1\n"
                    write "Hidden.fs" "module Hidden\nlet b = 1\n"
                    write "Quiet.fs" "// fsharpanalyzer: ignore-file FCC100\nmodule Quiet\nlet c = 1\n"
                    Directory.CreateDirectory(Path.Combine(temp, "shared")) |> ignore
                    write "shared/Dots.fs" "module Dots\nlet e = 1\n"
                    write "Lines.fs" "module Lines\n# 1 \"Hidden.fs\"\nlet d = 1\n"

                    write
                        "Files.fsproj"
                        """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <Compile Include="Åł(1)◙.fs" />
    <Compile Include="Hidden.fs" Condition="'$(DesignTimeBuild)' != 'true'" />
    <Compile Include="Quiet.fs" />
    <Compile Include="Lines.fs" />
    <Compile Include="shared\..\shared/Dots.fs" />
  </ItemGroup>
</Project>
"""

                    let fixture = Path.Combine(temp, "Files.fsproj")
                    let code, out, err = run root "dotnet" [ "restore"; fixture ]
                    Expect.equal code 0 $"restore: {out} {err}"

                    let analyze (env: (string * string) list) =
                        let sarif = Path.Combine(temp, "files.sarif")

                        let code, out, err =
                            runWith
                                env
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

                        [
                            for run in doc.RootElement.GetProperty("runs").EnumerateArray() do
                                for r in run.GetProperty("results").EnumerateArray() ->
                                    r.GetProperty("ruleId").GetString(),
                                    r.GetProperty("message").GetProperty("text").GetString()
                        ]

                    Expect.isEmpty (analyze []) "nothing without being asked"
                    let found = analyze [ "FCC_REPORT_FILES", "1" ]
                    Expect.all found (fun (rule, _) -> rule = "FCC100") $"%A{found}"

                    let made, others =
                        found
                        |> List.map (fun (_, message) -> message.Substring "Analyzed file: ".Length)
                        |> List.sort
                        |> List.partition (fun path ->
                            path.StartsWith(Path.Combine(temp, "obj") + string Path.DirectorySeparatorChar))

                    // The SDK drops the message of a file that asks for it, so such a file counts as not analyzed.
                    Expect.equal
                        others
                        (List.sort
                            [
                                Path.Combine(temp, "Åł(1)◙.fs")
                                Path.Combine(temp, "Lines.fs")
                                Path.Combine(temp, "shared", "Dots.fs")
                            ])
                        "full paths, and nothing else"

                    Expect.exists made (fun path -> path.EndsWith "Files.AssemblyInfo.fs") "also what the build made"
                finally
                    cleanup temp

            testCase "every flag in the README's commands and in the docs' inline code exists"
            <| fun () ->
                let root = repoRoot.Value

                let read (path: string) =
                    File.ReadAllText(path).Replace("\r\n", "\n")

                let readme = read (Path.Combine(root, "README.md"))

                let commands =
                    Regex.Matches(readme, "```bash\n(.*?)\n```", RegexOptions.Singleline)
                    |> Seq.collect (fun m -> m.Groups[1].Value.Split('\n'))
                    |> Seq.map (fun l -> l.Trim())
                    |> Seq.filter (fun l -> l.StartsWith "dotnet ")
                    |> List.ofSeq

                Expect.isNonEmpty commands "README commands"

                // The command each line runs, as far as `--help` needs it.
                let known =
                    [ "fsharp-analyzers"; "tool install"; "new tool-manifest"; "pack"; "restore" ]

                let helps = System.Collections.Generic.Dictionary<string, string>()

                let help (command: string) =
                    if not (helps.ContainsKey command) then
                        let code, out, err =
                            run root "dotnet" (List.ofArray (command.Split ' ') @ [ "--help" ])

                        Expect.equal code 0 $"{command} --help: {err}"
                        helps[command] <- out

                    helps[command]

                // A flag exists when the help text has it as a whole token (not part of a longer flag).
                let exists (helpText: string) (flag: string) =
                    Regex.IsMatch(helpText, $@"(?<![\w-]){Regex.Escape flag}(?![\w-])")

                let analyzersHelp = help "fsharp-analyzers"
                Expect.isFalse (exists analyzersHelp "--analyzers") "a truncated flag is not accepted"
                Expect.isFalse (exists analyzersHelp "--no-such-flag") "an unknown flag is not accepted"
                Expect.isFalse (exists (help "pack") "-q") "an unknown short flag is not accepted"

                let flags (text: string) =
                    Regex.Matches(text, @"(?<=\s)--?[a-z][a-z-]*") |> Seq.map (fun m -> m.Value)

                for line in commands do
                    let rest = line.Substring("dotnet ".Length)

                    let command =
                        known
                        |> List.tryFind (fun k -> rest = k || rest.StartsWith(k + " "))
                        |> Option.defaultWith (fun () -> failtestf "README command not checked: %s" line)

                    for flag in flags (" " + rest) do
                        Expect.isTrue (exists (help command) flag) $"'{flag}' in: {line}"

                // Flags in inline code (`--treat-as-error FCC001`) are fsharp-analyzers flags.
                let docs =
                    readme
                    :: (Directory.GetFiles(Path.Combine(root, "docs", "rules"), "*.md")
                        |> Array.map read
                        |> List.ofArray)

                let inline' =
                    docs
                    |> Seq.collect (fun d -> Regex.Matches(d, @"`(--[a-z][a-z-]*)[^`\n]*`"))
                    |> Seq.map (fun m -> m.Groups[1].Value)
                    |> Seq.distinct
                    |> List.ofSeq

                Expect.isNonEmpty inline' "inline flags"

                for flag in inline' do
                    Expect.isTrue (exists analyzersHelp flag) $"inline flag '{flag}'"
        ]
