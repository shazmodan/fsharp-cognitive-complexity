module FSharp.CognitiveComplexity.Tests.UnitsTests

open Expecto
open FSharp.CognitiveComplexity
open FSharp.CognitiveComplexity.Tests.Parse

let private names source =
    Units.units (parse source) |> List.map (fun u -> u.Name)

let private typesSource =
    """namespace Acme.Billing

module Invoices =
    let total xs = 0

    module Inner =
        let helper () = 1

type TokenService() =
    let cache = 1
    do printfn "constructed"
    abstract Refresh: unit -> unit
    default _.Refresh() = ()
    member this.Validate(token: string) = true
    static member Create() = TokenService()
    override _.ToString() = "t"
    member _.Name with get () = "n" and set (v: string) = ()
    member val Auto = 1 with get, set

    interface System.IDisposable with
        member _.Dispose() = ()

type Money =
    { Amount: decimal }

    member m.Double = { Amount = m.Amount * 2m }

exception Failed of string
    with
        member e.Describe() = "failed"
"""

[<Tests>]
let tests =
    testList
        "Units"
        [
            testCase "modules, nested modules, namespaces, classes, records and exceptions"
            <| fun () ->
                Expect.equal
                    (names typesSource)
                    [
                        "total"
                        "helper"
                        "cache"
                        "TokenService.Refresh"
                        "TokenService.Validate"
                        "TokenService.Create"
                        "TokenService.ToString"
                        "TokenService.Name"
                        "TokenService.Auto"
                        "TokenService.Dispose"
                        "Money.Double"
                        "Failed.Describe"
                    ]
                    "unit names in declaration order"

            testCase "a property with getter and setter is one unit with two bodies"
            <| fun () ->
                let u =
                    Units.units (parse typesSource)
                    |> List.find (fun u -> u.Name = "TokenService.Name")

                Expect.equal u.Bodies.Length 2 "bodies"
                Expect.equal u.Bindings.Length 2 "bindings"

            testCase "the name range is the name identifier"
            <| fun () ->
                let u =
                    Units.units (parse typesSource)
                    |> List.find (fun u -> u.Name = "TokenService.Validate")

                Expect.equal
                    (u.NameRange.StartLine, u.NameRange.StartColumn, u.NameRange.EndColumn)
                    (14, 16, 24)
                    "Validate"

            testCase "let rec … and … units share their recursive group"
            <| fun () ->
                let us =
                    Units.units (parse "module M\n\nlet rec f x = g x\nand g x = f x\n\nlet h x = x\n")

                Expect.equal (us |> List.map (fun u -> u.Name)) [ "f"; "g"; "h" ] "names"
                Expect.equal us[0].RecursiveGroup (set [ "f"; "g" ]) "f group"
                Expect.equal us[1].RecursiveGroup (set [ "f"; "g" ]) "g group"
                Expect.isEmpty us[2].RecursiveGroup "h group"

            testCase "anonymous and pattern bindings, operators and active patterns"
            <| fun () ->
                Expect.equal
                    (names "module M\n\nlet _ = 1\nlet a, b = 1, 2\nlet (+.) a b = a + b\nlet (|Even|Odd|) n = Even\n")
                    [ "<anonymous at line 3>"; "<anonymous at line 4>"; "(+.)"; "(|Even|Odd|)" ]
                    "names"

            testCase "module-level do, inner functions and lambdas are not units"
            <| fun () ->
                Expect.equal
                    (names
                        "module M\n\ndo printfn \"x\"\n\nlet outer x =\n    let inner y = y\n    List.map (fun z -> z) [ inner x ]\n")
                    [ "outer" ]
                    "names"

            testCase "signature files have no units"
            <| fun () ->
                let checker = FSharp.Compiler.CodeAnalysis.FSharpChecker.Create()

                let options =
                    { FSharp.Compiler.CodeAnalysis.FSharpParsingOptions.Default with
                        SourceFiles = [| "M.fsi" |]
                    }

                let result =
                    checker.ParseFile(
                        "M.fsi",
                        FSharp.Compiler.Text.SourceText.ofString "module M\n\nval f: int -> int\n",
                        options
                    )
                    |> Async.RunSynchronously

                Expect.isEmpty (Units.units result.ParseTree) "no units"
        ]
