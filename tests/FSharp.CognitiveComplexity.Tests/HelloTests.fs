module FSharp.CognitiveComplexity.Tests.HelloTests

open Expecto
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Analyzers
open FSharp.CognitiveComplexity.Tests.Parse

[<Tests>]
let tests =
    testList
        "Hello"
        [
            testCase "topLevelBindings finds bindings in the module and nested modules"
            <| fun () ->
                let tree =
                    parse "module M\n\nlet a = 1\nlet f x = x\n\nmodule Inner =\n    let g () = 2\n"

                let names = Units.topLevelBindings tree |> List.map (fun b -> b.Name)
                Expect.equal names [ "a"; "f"; "g" ] "names"

            testCase "the hello analyzer flags exactly the binding named todo, at its name"
            <| fun () ->
                let tree = parse "module M\n\nlet greeting = \"hi\"\n\nlet todo () = 42\n"

                match Analyzers.helloMessages tree with
                | [ m ] ->
                    Expect.equal m.Code "FCC000" "code"

                    Expect.equal
                        (m.Range.StartLine, m.Range.StartColumn, m.Range.EndColumn)
                        (5, 4, 8)
                        "name range (0-based columns)"
                | other -> failtestf "%A" other

            testCase "the range is the same with CRLF line endings"
            <| fun () ->
                let tree = parse "module M\r\n\r\nlet greeting = \"hi\"\r\n\r\nlet todo () = 42\r\n"

                match Analyzers.helloMessages tree with
                | [ m ] ->
                    Expect.equal
                        (m.Range.StartLine, m.Range.StartColumn, m.Range.EndLine, m.Range.EndColumn)
                        (5, 4, 5, 8)
                        "name range"
                | other -> failtestf "%A" other

            testCase "let rec ... and todo at module level is flagged"
            <| fun () ->
                let tree = parse "module M\n\nlet rec f () = todo ()\nand todo () = f ()\n"

                Expect.equal
                    (Analyzers.helloMessages tree |> List.map (fun m -> m.Range.StartLine))
                    [ 4 ]
                    "one message, on the and-binding"

            // ADR-006: the hello analyzer only looks at module-level let bindings.
            testCase "local lets, members and tuple patterns are out of scope (ADR-006)"
            <| fun () ->
                let source =
                    "module M\n\nlet f () =\n    let todo = 1\n    todo\n\nlet (todo, x) = (1, 2)\n\ntype T() =\n    member _.todo = 1\n"

                Expect.isEmpty (Analyzers.helloMessages (parse source)) "no messages"
        ]
