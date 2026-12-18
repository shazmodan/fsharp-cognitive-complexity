module FSharp.CognitiveComplexity.Tests.Fcc001Tests

open System.IO
open Expecto
open FSharp.Compiler.Syntax
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Analyzers
open FSharp.CognitiveComplexity.Tests.Parse

let private fixtureSource =
    lazy (File.ReadAllText(Path.Combine(Repo.root.Value, "tests", "fixtures", "Complexity", "Library.fs")))

[<Tests>]
let tests =
    testList
        "FCC001"
        [
            testCase "functions at 14, 15 and 16 give exactly one FCC001, for 16, at its name"
            <| fun () ->
                match Analyzers.fcc001Messages Analyzers.DefaultFcc001Limit (parse fixtureSource.Value) with
                | [ m ] ->
                    Expect.equal m.Code "FCC001" "code"
                    Expect.equal m.Severity FSharp.Analyzers.SDK.Severity.Warning "severity"

                    Expect.equal
                        (m.Range.StartLine, m.Range.StartColumn, m.Range.EndLine, m.Range.EndColumn)
                        (37, 4, 37, 7)
                        "the name identifier f16"

                    let matched = MessagesTests.fcc001Pattern.Match m.Message
                    Expect.isTrue matched.Success $"§8 pattern: {m.Message}"

                    Expect.equal
                        (matched.Groups[1].Value, matched.Groups[2].Value, matched.Groups[3].Value)
                        ("f16", "16", "15")
                        "groups"

                    Expect.stringContains
                        m.Message
                        "Top contributors: +1 if at line 38; +1 if at line 39;"
                        "contributors"
                | other -> failtestf "expected one message, got %A" other

            testCase "the editor analyzer produces the same diagnostics as the CLI analyzer"
            <| fun () ->
                let cli, editor = Contexts.forSource fixtureSource.Value
                let fromCli = Analyzers.fcc001Cli cli |> Async.RunSynchronously
                let fromEditor = Analyzers.fcc001Editor editor |> Async.RunSynchronously
                Expect.equal fromCli.Length 1 "one diagnostic"
                Expect.equal fromEditor fromCli "same diagnostics"

            testCase "an incomplete score is reported even below the limit"
            <| fun () ->
                let u = Units.units (parse "module M\n\nlet f x = g x\n") |> List.head

                match List.head u.Bodies with
                | SynExpr.App(flag, isInfix, g, x, r) ->
                    let mutable e = g

                    for _ in 1..200_000 do
                        e <- SynExpr.App(flag, isInfix, e, x, r)

                    match Analyzers.fcc001ForUnits 15 [ { u with Bodies = [ e ] } ] with
                    | [ m ] ->
                        Expect.equal m.Code "FCC001" "code"

                        Expect.stringStarts
                            m.Message
                            "Incomplete cognitive complexity: 'f' is nested too deeply"
                            "message"

                        Expect.equal m.Range u.NameRange "at the name"
                    | other -> failtestf "%A" other
                | other -> failtestf "unexpected shape %A" other

            testCase "a unit at the limit is not reported"
            <| fun () ->
                Expect.isEmpty (Analyzers.fcc001Messages 16 (parse fixtureSource.Value)) "limit 16"
                Expect.equal (Analyzers.fcc001Messages 13 (parse fixtureSource.Value)).Length 3 "limit 13"

            testCase "a file nested too deeply to find its units gets one FCC001 at its start"
            <| fun () ->
                match parse "module M\n\nmodule A =\n    let x = 1\n" with
                | ParsedInput.ImplFile(ParsedImplFileInput(file, isScript, qn, hashes, [ m ], flags, trivia, ids)) ->
                    let (SynModuleOrNamespace(longId, isRec, kind, decls, xml, attrs, access, mr, mtr)) =
                        m

                    match decls with
                    | [ SynModuleDecl.NestedModule(info, nRec, inner, cont, nr, ntr) ] ->
                        let mutable deep = inner

                        for _ in 1..200_000 do
                            // Two declarations per level: List.collect tail-calls into a single-element list.
                            deep <- SynModuleDecl.NestedModule(info, nRec, deep, cont, nr, ntr) :: inner

                        let root =
                            SynModuleOrNamespace(longId, isRec, kind, deep, xml, attrs, access, mr, mtr)

                        let input =
                            ParsedInput.ImplFile(
                                ParsedImplFileInput(file, isScript, qn, hashes, [ root ], flags, trivia, ids)
                            )

                        match Analyzers.fcc001Messages 15 input with
                        | [ msg ] ->
                            Expect.equal msg.Code "FCC001" "code"
                            Expect.equal msg.Message Messages.fcc001FileTooDeep "message"
                            Expect.equal (msg.Range.StartLine, msg.Range.StartColumn) (1, 0) "file start"
                        | other -> failtestf "%A" other

                        Expect.isEmpty (Analyzers.helloMessages input) "the hello analyzer does not crash either"
                    | other -> failtestf "unexpected shape %A" other
                | other -> failtestf "unexpected shape %A" other

            testCase "any non-fatal exception becomes one FCC001 at the start of the file"
            <| fun () ->
                match Analyzers.failClosed "Test.fs" (fun () -> invalidOp "boom") with
                | [ m ] ->
                    Expect.equal m.Code "FCC001" "code"
                    Expect.equal m.Message (Messages.fcc001Failed "InvalidOperationException") "message"
                    Expect.equal (m.Range.FileName, m.Range.StartLine) ("Test.fs", 1) "file start"
                | other -> failtestf "%A" other

            testCase "cancellation is not swallowed"
            <| fun () ->
                Expect.throwsT<System.OperationCanceledException>
                    (fun () ->
                        Analyzers.failClosed "Test.fs" (fun () -> raise (System.OperationCanceledException()))
                        |> ignore)
                    "propagates"
        ]
