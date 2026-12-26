module FSharp.CognitiveComplexity.Tests.FilesTests

open Expecto
open FSharp.CognitiveComplexity.Analyzers

[<Tests>]
let tests =
    testList
        "Analyzed files"
        [
            testCase "only the value 1 asks for them"
            <| fun () ->
                Expect.isTrue (Files.isAskedFor "1") "1"

                for value in [ null; ""; "0"; "true"; " 1" ] do
                    Expect.isFalse (Files.isAskedFor value) $"'{value}'"

            testCase "a file is one info with its path as it is"
            <| fun () ->
                let path = "/r/a b\n◙∕ł/../Ä (limit 9).fs"

                match Analyzers.fileMessages true path with
                | [ m ] ->
                    Expect.equal m.Code "FCC100" "code"
                    Expect.equal m.Severity FSharp.Analyzers.SDK.Severity.Info "never fails a run"
                    Expect.equal m.Message ("Analyzed file: " + path) "not shortened or cleaned"
                | other -> failtestf "expected one message: %A" other

            testCase "nothing without being asked"
            <| fun () -> Expect.isEmpty (Analyzers.fileMessages false "/r/A.fs") "none"

            testCase "editors have no entry point for it"
            <| fun () ->
                let withAttribute (attribute: System.Type) =
                    typeof<Config.Config>.Assembly.GetTypes()
                    |> Seq.collect _.GetProperties()
                    |> Seq.filter (fun property -> property.IsDefined(attribute, true))
                    |> Seq.map _.Name
                    |> Seq.sort
                    |> List.ofSeq

                Expect.equal
                    (withAttribute typeof<FSharp.Analyzers.SDK.EditorAnalyzerAttribute>)
                    [ "fccEditor" ]
                    "editor"

                Expect.equal
                    (withAttribute typeof<FSharp.Analyzers.SDK.CliAnalyzerAttribute>)
                    [ "fccCli"; "filesCli" ]
                    "command line"

            testCase "a path that JSON cannot hold is not reported, because it would look like another one"
            <| fun () ->
                for path in
                    [
                        "/r/\uFFFD.fs"
                        "/r/" + string (char 0xD800) + ".fs"
                        "/r/" + string (char 0xDC00)
                    ] do
                    Expect.isEmpty (Analyzers.fileMessages true path) "none"

                Expect.hasLength (Analyzers.fileMessages true "/r/😀.fs") 1 "a pair of surrogates is a character"
        ]
