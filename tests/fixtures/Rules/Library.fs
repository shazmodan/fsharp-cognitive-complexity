/// Fixture for FCC002-FCC004: each rule at its limit and at limit + 1.
module Rules

let nest2 x =
    match x with
    | Some y ->
        match y with
        | 0 -> 0
        | _ -> 1
    | None -> 2

let nest3 x =
    match x with
    | Some y ->
        match y with
        | Some z ->
            match z with
            | 0 -> 0
            | _ -> 1
        | None -> 2
    | None -> 3

let params5 a b (c, d) e = a + b + c + d + e

let params6 a b (c, d) e f = a + b + c + d + e + f

let lines40 () =
    printfn "line 1"
    printfn "line 2"
    printfn "line 3"

    printfn "line 4"
    printfn "line 5"
    printfn "line 6"
    // a comment-only line
    printfn "line 7"
    printfn "line 8"
    (* a block comment *)
    printfn "line 9"
    printfn "line 10"
    printfn "line 11"
    printfn "line 12"
    printfn "line 13"

    printfn "line 14"
    printfn "line 15"
    printfn "line 16"
    // a comment-only line
    printfn "line 17"
    printfn "line 18"
    (* a block comment *)
    printfn "line 19"
    printfn "line 20"
    printfn "line 21"
    printfn "line 22"
    printfn "line 23"

    printfn "line 24"
    printfn "line 25"
    printfn "line 26"
    // a comment-only line
    printfn "line 27"
    printfn "line 28"
    (* a block comment *)
    printfn "line 29"
    printfn "line 30"
    printfn "line 31"
    printfn "line 32"
    printfn "line 33"

    printfn "line 34"
    printfn "line 35"
    printfn "line 36"
    // a comment-only line
    printfn "line 37"
    printfn "line 38"
    (* a block comment *)
    printfn "line 39"

let lines41 () =
    printfn "line 1"
    printfn "line 2"
    printfn "line 3"

    printfn "line 4"
    printfn "line 5"
    printfn "line 6"
    // a comment-only line
    printfn "line 7"
    printfn "line 8"
    (* a block comment *)
    printfn "line 9"
    printfn "line 10"
    printfn "line 11"
    printfn "line 12"
    printfn "line 13"

    printfn "line 14"
    printfn "line 15"
    printfn "line 16"
    // a comment-only line
    printfn "line 17"
    printfn "line 18"
    (* a block comment *)
    printfn "line 19"
    printfn "line 20"
    printfn "%s" """first

third
last"""
    printfn "line 25"
    printfn "line 26"

    printfn "line 27"
    printfn "line 28"
    printfn "line 29"
    // a comment-only line
    printfn "line 30"
    printfn "line 31"
    (* a block comment *)
    printfn "line 32"
    printfn "line 33"
    printfn "line 34"
    printfn "line 35"
    printfn "line 36"

    printfn "line 37"
    printfn "line 38"
    printfn "line 39"
    // a comment-only line
    printfn "line 40"
