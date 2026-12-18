module FSharp.CognitiveComplexity.Tests.ConfigTests

open System
open System.IO
open Expecto
open FSharp.CognitiveComplexity.Analyzers

let private withTempDir (f: string -> unit) =
    let dir = Path.Combine(Path.GetTempPath(), $"fcc-config-{Guid.NewGuid():N}")
    Directory.CreateDirectory dir |> ignore

    try
        f dir
    finally
        try
            Directory.Delete(dir, true)
        with _ ->
            ()

let private isError (r: Result<_, string>) =
    match r with
    | Error _ -> true
    | Ok _ -> false

[<Tests>]
let tests =
    testList
        "Config"
        [
            testCase "a valid file sets limits and enables or disables rules"
            <| fun () ->
                match Config.parse """{ "rules": { "FCC001": { "limit": 20 }, "FCC004": { "enabled": false } } }""" with
                | Ok c ->
                    Expect.equal c.Fcc001 { Enabled = true; Limit = 20 } "FCC001"
                    Expect.equal c.Fcc004 { Enabled = false; Limit = 40 } "FCC004"
                    Expect.equal c.Fcc002 Config.defaults.Fcc002 "FCC002 default"
                | Error e -> failtest e

            testCase "a limit of 0 is allowed (for example no parameters at all)"
            <| fun () ->
                match Config.parse """{ "rules": { "FCC003": { "limit": 0 } } }""" with
                | Ok c -> Expect.equal c.Fcc003.Limit 0 "0"
                | Error e -> failtest e

            testCase "an empty object means defaults"
            <| fun () -> Expect.equal (Config.parse "{}") (Ok Config.defaults) "defaults"

            testCase "invalid files are rejected: wrong types, bad limits, unknown keys, duplicates, depth, syntax"
            <| fun () ->
                for text in
                    [
                        """{ "rules": { "FCC001": { "limit": "15" } } }"""
                        """{ "rules": { "FCC001": { "enabled": 1 } } }"""
                        """{ "rules": { "FCC001": { "limit": -1 } } }"""
                        """{ "rules": { "FCC001": { "limit": 2.5 } } }"""
                        """{ "rules": { "FCC001": { "limit": 1e400 } } }"""
                        """{ "rules": { "FCC001": { "limit": 99999999999 } } }"""
                        """{ "rules": { "FCC009": {} } }"""
                        """{ "rules": { "FCC001": { "limt": 3 } } }"""
                        """{ "rule": {} }"""
                        """{ "rules": [] }"""
                        """{ "rules": { "FCC001": { "limit": 3, "limit": 4 } } }"""
                        """[]"""
                        """{ "rules": { "FCC001": { "limit": 3 }, } }"""
                        """{ // comment
                           }"""
                        String.replicate 50 """{ "a": """ + "1" + String.replicate 50 "}"
                        ""
                    ] do
                    Expect.isTrue (isError (Config.parse text)) $"rejects {text}"

            testCase "find stops at the first directory that contains .git"
            <| fun () ->
                withTempDir (fun root ->
                    let repo = Path.Combine(root, "repo")
                    let src = Path.Combine(repo, "src", "Lib")
                    Directory.CreateDirectory src |> ignore
                    File.WriteAllText(Path.Combine(root, Config.FileName), "{}")

                    Expect.equal (Config.find src) None "outside a repository: none (not even in a parent)"

                    Directory.CreateDirectory(Path.Combine(repo, ".git")) |> ignore
                    Expect.equal (Config.find src) None "not above the repository root"
                    File.WriteAllText(Path.Combine(repo, Config.FileName), "{}")
                    Expect.equal (Config.find src) (Some(Path.Combine(repo, Config.FileName))) "at the repository root")

            testCase "a 10 MB file gives defaults and an error, without reading it whole"
            <| fun () ->
                withTempDir (fun dir ->
                    Directory.CreateDirectory(Path.Combine(dir, ".git")) |> ignore
                    let path = Path.Combine(dir, Config.FileName)

                    do
                        use f = File.Create path
                        f.SetLength(10L * 1024L * 1024L)

                    let loaded = Config.load (Path.Combine(dir, "Library.fs"))
                    Expect.equal loaded.Config Config.defaults "defaults"
                    Expect.equal loaded.Path (Some path) "path"
                    Expect.isSome loaded.Error "error"
                    Expect.stringContains loaded.Error.Value "larger than 64 KB" "reason")

            testCase "UNC paths are not searched"
            <| fun () -> Expect.equal (Config.find @"\\server\share\repo\src") None "no network lookups"

            testCase "empty files and links are rejected without being opened as configuration"
            <| fun () ->
                withTempDir (fun dir ->
                    let empty = Path.Combine(dir, "empty.json")
                    File.WriteAllText(empty, "")
                    Expect.isTrue (isError (Config.read empty)) "empty"
                    let target = Path.Combine(dir, "target.json")
                    File.WriteAllText(target, "{}")
                    let link = Path.Combine(dir, Config.FileName)

                    let created =
                        try
                            File.CreateSymbolicLink(link, target) |> ignore
                            true
                        with
                        | :? System.UnauthorizedAccessException
                        | :? IOException -> false // creating links needs a privilege on Windows

                    if created then
                        match Config.read link with
                        | Error reason -> Expect.stringContains reason "link" "reason"
                        | Ok _ -> failtest "a link was read")

            testCase "rejection reasons are truncated"
            <| fun () ->
                withTempDir (fun dir ->
                    let path = Path.Combine(dir, Config.FileName)
                    File.WriteAllText(path, "{ \"" + String.replicate 5000 "k" + "\": 1 }")

                    match Config.read path with
                    | Error reason -> Expect.isLessThanOrEqual reason.Length (Config.MaxReasonLength + 1) "short"
                    | Ok _ -> failtest "accepted")

            testCase "load caches by last-write time and sees changes"
            <| fun () ->
                withTempDir (fun dir ->
                    Directory.CreateDirectory(Path.Combine(dir, ".git")) |> ignore
                    let path = Path.Combine(dir, Config.FileName)
                    let file = Path.Combine(dir, "Library.fs")
                    File.WriteAllText(path, """{ "rules": { "FCC003": { "limit": 7 } } }""")
                    Expect.equal (Config.load file).Config.Fcc003.Limit 7 "first"
                    File.WriteAllText(path, """{ "rules": { "FCC003": { "limit": 9 } } }""")
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes 1.0)
                    Expect.equal (Config.load file).Config.Fcc003.Limit 9 "after a change"
                    File.WriteAllText(path, """{ "rules": { "FCC003": { "limit": "x" } } }""")
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes 2.0)
                    let loaded = Config.load file
                    Expect.equal loaded.Config Config.defaults "invalid → defaults"
                    Expect.isSome loaded.Error "error")

            testCase "an invalid file gives exactly one info diagnostic at the start of the analyzed file"
            <| fun () ->
                let loaded: Config.Loaded =
                    {
                        Config = Config.defaults
                        Path = Some "/repo/fcc.json"
                        Error = Some "unknown key 'x\u202E'"
                    }

                match Analyzers.configMessages "/repo/src/Library.fs" loaded with
                | [ m ] ->
                    Expect.equal m.Severity FSharp.Analyzers.SDK.Severity.Info "info"
                    Expect.equal m.Code "FCC099" "code"
                    Expect.equal m.Range.StartLine 1 "file start"
                    Expect.isFalse (m.Message.Contains "\u202E") "sanitized"
                | other -> failtestf "%A" other

                Expect.isEmpty (Analyzers.configMessages "x.fs" { loaded with Error = None }) "valid → none"
        ]
