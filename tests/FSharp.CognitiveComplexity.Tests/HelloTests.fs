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
        ]
