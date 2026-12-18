# Cognitive complexity for F# — specification (v1)

This file is the specification of FCC001 and it is executable: every fenced F# block preceded by
a line `<!-- expect: … -->` is parsed and scored by `SpecTests`, which fails if the score differs.
Keys: `FCC001=<n>` (required) and `unit=<name>` (the unit to score when the block has several).
Scoring rules may change only through an ADR that updates this file and its tests together (plan §3).

Based on the three principles of cognitive complexity (G. Ann Campbell, SonarSource, 2017): ignore
shorthand that makes code readable; +1 for each break in linear flow; extra cost for flow breaks
that are nested.

## Units

A unit is each top-level `let` binding in a module (functions and values), each `let` binding in a
class, and each member of a type (`member`, `static member`, `override`, `default`, interface
implementations, `member val`). A property's getter and setter form one unit. Inner functions and
lambdas are scored inside their enclosing unit. `do` bindings are not units.

Let **N** be the nesting level; it starts at 0 in the body of a unit.

## Rules

### Structural increments: +1 + N
| Construct | Notes |
|---|---|
| `if … then` | The first `if` of a chain. |
| `match` / `match!` / `function` | Once per match, regardless of the number of cases. |
| `try … with` | +1+N for the `with` handler. `try … finally` costs 0. |
| `for`, `for … in`, `while`, `while!` | Also in list, array and sequence expressions. |

### Hybrid increments: +1 (no nesting penalty)
| Construct | Notes |
|---|---|
| `elif` / `else if` | Any `if` that is directly the `else` branch is a link of the chain, not a nested `if`, however it is laid out. |
| `else` | The final `else` of an `if` chain. |

### Fundamental increments: +1 (no nesting penalty)
| Construct | Notes |
|---|---|
| Boolean operator sequences | +1 per run of the same operator (`&&` or `\|\|`), +1 again each time the operator changes. `not` costs 0. |
| `when` guard | +1 per guard. |
| Recursion | +1 per call (application) of a `let rec` binding from inside its own group's bodies. |

### Nesting level increases (no increment by itself)
N increases by 1 inside: branches of `if`/`elif`/`else`; match case bodies (and `when` guards);
`with` handler bodies; loop bodies; lambdas (`fun`, `_.Member`); inner functions (let-bound with
parameters, inside a unit); object expression members.

### Free (0, no nesting)
Pipelines and composition (`|>`, `||>`, `>>`, `<|`), computation expression builders and their
bodies, `let!`/`do!`/`use!`/`and!`, `use`, active pattern usage, records/unions/tuples
construction, `Option.map`-style calls (the lambda inside still nests), `try … finally`,
sequential expressions, conditions of `if`/`while` and the scrutinee of `match` (scored at the
current level).

## Interpretation notes (ADR-008)

These follow plan §4 literally where it is precise, and decide what it leaves open.

- **Chain links** depend on the shape of the tree, not on layout: `elif`, `else if` and an `if`
  on its own line directly under `else` are all links. Parentheses (`else (if …)`) make a
  nested `if`.
- **Lambdas always nest**, including a lambda that is the whole body of a unit
  (`let h = fun next ctx -> …` costs one level more than `let h next ctx = …`). Curried lambdas
  (`fun a b -> …`) nest once.
- **Boolean sequences** are taken over a maximal `&&`/`||` expression, looking through
  parentheses; operands such as `not (…)` start a new expression.
- **Recursion** counts calls only, including partial application (`walk f`); passing the
  function as a value (`List.iter loop xs`) does not count. A local `let` (recursive or not)
  of the same name shadows the outer name in its own body and in the code after it. Lambda
  parameters and pattern variables do not shadow.
- **Inner functions** nest their body; inner values (no parameters) do not.
- **Too deep to score.** If an expression is nested too deeply to walk on the available stack,
  scoring stops and the score is marked incomplete instead of crashing the host. Long statement
  lists, `elif` chains and `&&`/`||` chains are walked without recursion.

## Examples

### Free constructs

<!-- expect: FCC001=0 -->
```fsharp
let total items = items |> List.filter isActive |> List.sumBy price
```

<!-- expect: FCC001=0 -->
```fsharp
let pipeline = parse >> validate >> save
```

<!-- expect: FCC001=0 -->
```fsharp
let steps () =
    printfn "a"
    printfn "b"
    printfn "c"
```

<!-- expect: FCC001=0 -->
```fsharp
let make a b = { Name = a; Age = b }, Some(a, b), [ a; b ], (a, b)
```

<!-- expect: FCC001=0 -->
```fsharp
let doubled x = x |> Option.map (fun v -> v * 2)
```

<!-- expect: FCC001=0 -->
```fsharp
let workflow () =
    async {
        let! a = getA ()
        and! b = getB ()
        use! conn = connect ()
        do! save a b
        return a + b
    }
```

<!-- expect: FCC001=0 -->
```fsharp
let readAll (path: string) =
    use reader = new System.IO.StreamReader(path)
    reader.ReadToEnd()
```

<!-- expect: FCC001=0 -->
```fsharp
let withLock f =
    try
        f ()
    finally
        release ()
```

<!-- expect: FCC001=0 -->
```fsharp
let greet name = $"Hello {name}" |> printfn "%s"
```

### if, elif, else

<!-- expect: FCC001=1 -->
```fsharp
let warn x = if x then printfn "warn"
```

<!-- expect: FCC001=2 -->
```fsharp
let sign x = if x < 0 then -1 else 1
```

<!-- expect: FCC001=4 -->
```fsharp
let grade s = if s > 90 then A elif s > 80 then B elif s > 70 then C else F
```

<!-- expect: FCC001=5 -->
```fsharp
let size n =
    if n < 10 then "xs"
    elif n < 100 then "s"
    elif n < 1000 then "m"
    elif n < 10000 then "l"
    else "xl"
```

<!-- expect: FCC001=3 -->
```fsharp
let pick x = if x = 1 then "a" else if x = 2 then "b" else "c"
```

An `if` on its own line directly under `else` is still a link of the chain:

<!-- expect: FCC001=3 -->
```fsharp
let pick2 x =
    if x = 1 then
        "a"
    else
        if x = 2 then "b" else "c"
```

Parentheses make a genuinely nested `if`, which starts a new chain at nesting 1:

<!-- expect: FCC001=5 -->
```fsharp
let pick3 x =
    if x = 1 then
        "a"
    else
        (if x = 2 then "b" else "c")
```

<!-- expect: FCC001=5 -->
```fsharp
let classify a b =
    if a then
        if b then 1 else 2
    else
        3
```

<!-- expect: FCC001=4 -->
```fsharp
let labels xs = xs |> List.map (fun x -> if x = 1 then "a" elif x = 2 then "b" else "c")
```

<!-- expect: FCC001=3 -->
```fsharp
let both a b = if a && b then 1 else 0
```

### match, function, match!

<!-- expect: FCC001=1 -->
```fsharp
let describe = function Red -> "r" | Green -> "g" | Blue -> "b"
```

<!-- expect: FCC001=3 -->
```fsharp
let f a b = match a with Some x -> (match b with Some y -> x + y | None -> x) | None -> 0
```

<!-- expect: FCC001=2 -->
```fsharp
let h x = match x with n when n > 0 -> "pos" | _ -> "non-pos"
```

<!-- expect: FCC001=2 -->
```fsharp
let signOf = function n when n < 0 -> -1 | 0 -> 0 | _ -> 1
```

<!-- expect: FCC001=1 -->
```fsharp
let run () = task { match! load () with Ok v -> return v | Error e -> return failwith e }
```

<!-- expect: FCC001=2 -->
```fsharp
let names xs = xs |> List.choose (fun x -> match x with Some v -> Some v | None -> None)
```

<!-- expect: FCC001=6 -->
```fsharp
let summarize items =
    match items with
    | [] -> 0
    | xs when List.length xs > 10 -> xs |> List.sumBy (fun x -> if x > 0 then x else 0)
    | xs -> List.sum xs
```

<!-- expect: FCC001=1 -->
```fsharp
let describeNumber n =
    match n with
    | Even -> "even"
    | Odd -> "odd"
```

<!-- expect: FCC001=3 -->
```fsharp
let route req =
    match req.Method, req.Path with
    | "GET", "/" -> index ()
    | "POST", path when path.StartsWith "/api" && authorized req -> api req
    | _ -> notFound ()
```

### try … with

<!-- expect: FCC001=1 -->
```fsharp
let parse s =
    try
        int s
    with _ ->
        0
```

<!-- expect: FCC001=2 -->
```fsharp
let parseOr s =
    try
        int s
    with
    | :? System.FormatException as e when e.Message <> "" -> 0
    | _ -> 1
```

<!-- expect: FCC001=4 -->
```fsharp
let safe f =
    try
        f ()
    with e ->
        if e.Message = "" then 0 else 1
```

<!-- expect: FCC001=1 -->
```fsharp
let load () =
    task {
        try
            return! fetch ()
        with ex ->
            return fallback
    }
```

### Loops

<!-- expect: FCC001=1 -->
```fsharp
let printAll xs =
    for x in xs do
        printfn "%d" x
```

<!-- expect: FCC001=3 -->
```fsharp
let countdown n =
    for i = n downto 1 do
        if i % 2 = 0 then printfn "%d" i
```

<!-- expect: FCC001=1 -->
```fsharp
let drain (q: System.Collections.Generic.Queue<int>) =
    while q.Count > 0 do
        q.Dequeue() |> ignore
```

<!-- expect: FCC001=1 -->
```fsharp
let pump (reader: Reader) =
    task {
        while! reader.ReadAsync() do
            handle reader
    }
```

<!-- expect: FCC001=3 -->
```fsharp
let grid n =
    for i in 1..n do
        for j in 1..n do
            printfn "%d %d" i j
```

<!-- expect: FCC001=1 -->
```fsharp
let squares n = [ for i in 1..n -> i * i ]
```

### Boolean operators

<!-- expect: FCC001=1 -->
```fsharp
let all3 a b c = a && b && c
```

<!-- expect: FCC001=2 -->
```fsharp
let mixed a b c = a && b || c
```

<!-- expect: FCC001=3 -->
```fsharp
let alternating a b c d = a && b || c && d
```

<!-- expect: FCC001=1 -->
```fsharp
let grouped a b c = (a && b) && c
```

<!-- expect: FCC001=1 -->
```fsharp
let negated a b = not (a && b)
```

<!-- expect: FCC001=2 -->
```fsharp
let inner a b c = a && not (b || c)
```

### Recursion

<!-- expect: FCC001=3 -->
```fsharp
let rec factorial n =
    if n <= 1 then 1 else n * factorial (n - 1)
```

<!-- expect: FCC001=3 unit=isEven -->
```fsharp
let rec isEven n =
    if n = 0 then true else isOdd (n - 1)

and isOdd n =
    if n = 0 then false else isEven (n - 1)
```

<!-- expect: FCC001=1 -->
```fsharp
let rec walk f xs = xs |> List.iter (walk f)
```

A call inside a lambda is still a call:

<!-- expect: FCC001=1 -->
```fsharp
let rec visitAll (nodes: Node list) = nodes |> List.iter (fun n -> visitAll n.Children)
```

Passing the function as a value is not a call:

<!-- expect: FCC001=0 -->
```fsharp
let rec loop xs = List.iter loop xs
```

A local binding shadows the recursive name:

<!-- expect: FCC001=0 -->
```fsharp
let rec count x =
    let count = fun y -> y + 1
    count x
```

<!-- expect: FCC001=4 -->
```fsharp
let rec outer x =
    let rec outer y = if y > 0 then outer (y - 1) else 0
    outer x
```

### Inner functions and lambdas

<!-- expect: FCC001=3 -->
```fsharp
let sumList xs =
    let rec go acc ys =
        match ys with
        | [] -> acc
        | y :: rest -> go (acc + y) rest

    go 0 xs
```

<!-- expect: FCC001=1 -->
```fsharp
let report x =
    let label = match x with Some _ -> "some" | None -> "none"
    label
```

<!-- expect: FCC001=3 -->
```fsharp
let g xs = xs |> List.map (fun x -> if x > 0 then x else -x)
```

<!-- expect: FCC001=3 -->
```fsharp
let pairs xs = xs |> List.collect (fun a b -> if a > b then [ a ] else [])
```

A lambda nests even when it is the whole body of a unit:

<!-- expect: FCC001=3 -->
```fsharp
let handler =
    fun next ctx ->
        if authorized ctx then next ctx else forbidden ctx
```

<!-- expect: FCC001=1 -->
```fsharp
let lengths xs = xs |> List.map _.Length |> List.filter (fun n -> n > 0 && n < 10)
```

### Object expressions and members

<!-- expect: FCC001=3 -->
```fsharp
let comparer =
    { new System.Collections.Generic.IComparer<int> with
        member _.Compare(a, b) = if a < b then -1 else 1 }
```

<!-- expect: FCC001=6 -->
```fsharp
let resource (log: string -> unit) =
    { new System.Object() with
        member _.ToString() = if verbose then "resource" else "r"
      interface System.IDisposable with
        member _.Dispose() = if disposed then () else log "dispose" }
```

<!-- expect: FCC001=1 -->
```fsharp
let widget x =
    { new Base(match x with Some v -> v | None -> 0) with
        member _.Draw() = () }
```

<!-- expect: FCC001=3 unit=TokenService.Validate -->
```fsharp
type TokenService() =
    member this.Validate(token: string) =
        if token = "" then false
        elif token.Length < 10 then false
        else true
```

<!-- expect: FCC001=3 unit=Counter.Count -->
```fsharp
type Counter() =
    let mutable count = 0

    member _.Count
        with get () = if count < 0 then 0 else count
        and set v = if v >= 0 then count <- v
```

<!-- expect: FCC001=2 unit=(|Even|Odd|) -->
```fsharp
let (|Even|Odd|) n = if n % 2 = 0 then Even else Odd
```

### A flat 200-case match

A flat match is one decision, however many cases it has.

<!-- expect: FCC001=1 -->
```fsharp
let codeName (c: Code) =
    match c with
    | C1 -> "c1"
    | C2 -> "c2"
    | C3 -> "c3"
    | C4 -> "c4"
    | C5 -> "c5"
    | C6 -> "c6"
    | C7 -> "c7"
    | C8 -> "c8"
    | C9 -> "c9"
    | C10 -> "c10"
    | C11 -> "c11"
    | C12 -> "c12"
    | C13 -> "c13"
    | C14 -> "c14"
    | C15 -> "c15"
    | C16 -> "c16"
    | C17 -> "c17"
    | C18 -> "c18"
    | C19 -> "c19"
    | C20 -> "c20"
    | C21 -> "c21"
    | C22 -> "c22"
    | C23 -> "c23"
    | C24 -> "c24"
    | C25 -> "c25"
    | C26 -> "c26"
    | C27 -> "c27"
    | C28 -> "c28"
    | C29 -> "c29"
    | C30 -> "c30"
    | C31 -> "c31"
    | C32 -> "c32"
    | C33 -> "c33"
    | C34 -> "c34"
    | C35 -> "c35"
    | C36 -> "c36"
    | C37 -> "c37"
    | C38 -> "c38"
    | C39 -> "c39"
    | C40 -> "c40"
    | C41 -> "c41"
    | C42 -> "c42"
    | C43 -> "c43"
    | C44 -> "c44"
    | C45 -> "c45"
    | C46 -> "c46"
    | C47 -> "c47"
    | C48 -> "c48"
    | C49 -> "c49"
    | C50 -> "c50"
    | C51 -> "c51"
    | C52 -> "c52"
    | C53 -> "c53"
    | C54 -> "c54"
    | C55 -> "c55"
    | C56 -> "c56"
    | C57 -> "c57"
    | C58 -> "c58"
    | C59 -> "c59"
    | C60 -> "c60"
    | C61 -> "c61"
    | C62 -> "c62"
    | C63 -> "c63"
    | C64 -> "c64"
    | C65 -> "c65"
    | C66 -> "c66"
    | C67 -> "c67"
    | C68 -> "c68"
    | C69 -> "c69"
    | C70 -> "c70"
    | C71 -> "c71"
    | C72 -> "c72"
    | C73 -> "c73"
    | C74 -> "c74"
    | C75 -> "c75"
    | C76 -> "c76"
    | C77 -> "c77"
    | C78 -> "c78"
    | C79 -> "c79"
    | C80 -> "c80"
    | C81 -> "c81"
    | C82 -> "c82"
    | C83 -> "c83"
    | C84 -> "c84"
    | C85 -> "c85"
    | C86 -> "c86"
    | C87 -> "c87"
    | C88 -> "c88"
    | C89 -> "c89"
    | C90 -> "c90"
    | C91 -> "c91"
    | C92 -> "c92"
    | C93 -> "c93"
    | C94 -> "c94"
    | C95 -> "c95"
    | C96 -> "c96"
    | C97 -> "c97"
    | C98 -> "c98"
    | C99 -> "c99"
    | C100 -> "c100"
    | C101 -> "c101"
    | C102 -> "c102"
    | C103 -> "c103"
    | C104 -> "c104"
    | C105 -> "c105"
    | C106 -> "c106"
    | C107 -> "c107"
    | C108 -> "c108"
    | C109 -> "c109"
    | C110 -> "c110"
    | C111 -> "c111"
    | C112 -> "c112"
    | C113 -> "c113"
    | C114 -> "c114"
    | C115 -> "c115"
    | C116 -> "c116"
    | C117 -> "c117"
    | C118 -> "c118"
    | C119 -> "c119"
    | C120 -> "c120"
    | C121 -> "c121"
    | C122 -> "c122"
    | C123 -> "c123"
    | C124 -> "c124"
    | C125 -> "c125"
    | C126 -> "c126"
    | C127 -> "c127"
    | C128 -> "c128"
    | C129 -> "c129"
    | C130 -> "c130"
    | C131 -> "c131"
    | C132 -> "c132"
    | C133 -> "c133"
    | C134 -> "c134"
    | C135 -> "c135"
    | C136 -> "c136"
    | C137 -> "c137"
    | C138 -> "c138"
    | C139 -> "c139"
    | C140 -> "c140"
    | C141 -> "c141"
    | C142 -> "c142"
    | C143 -> "c143"
    | C144 -> "c144"
    | C145 -> "c145"
    | C146 -> "c146"
    | C147 -> "c147"
    | C148 -> "c148"
    | C149 -> "c149"
    | C150 -> "c150"
    | C151 -> "c151"
    | C152 -> "c152"
    | C153 -> "c153"
    | C154 -> "c154"
    | C155 -> "c155"
    | C156 -> "c156"
    | C157 -> "c157"
    | C158 -> "c158"
    | C159 -> "c159"
    | C160 -> "c160"
    | C161 -> "c161"
    | C162 -> "c162"
    | C163 -> "c163"
    | C164 -> "c164"
    | C165 -> "c165"
    | C166 -> "c166"
    | C167 -> "c167"
    | C168 -> "c168"
    | C169 -> "c169"
    | C170 -> "c170"
    | C171 -> "c171"
    | C172 -> "c172"
    | C173 -> "c173"
    | C174 -> "c174"
    | C175 -> "c175"
    | C176 -> "c176"
    | C177 -> "c177"
    | C178 -> "c178"
    | C179 -> "c179"
    | C180 -> "c180"
    | C181 -> "c181"
    | C182 -> "c182"
    | C183 -> "c183"
    | C184 -> "c184"
    | C185 -> "c185"
    | C186 -> "c186"
    | C187 -> "c187"
    | C188 -> "c188"
    | C189 -> "c189"
    | C190 -> "c190"
    | C191 -> "c191"
    | C192 -> "c192"
    | C193 -> "c193"
    | C194 -> "c194"
    | C195 -> "c195"
    | C196 -> "c196"
    | C197 -> "c197"
    | C198 -> "c198"
    | C199 -> "c199"
    | C200 -> "c200"
```
