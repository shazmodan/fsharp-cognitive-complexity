/// Configuration from `fcc.json` (ADR-004): found by walking up from the analyzed file's directory,
/// stopping at the first directory containing `.git`; strict and bounded; cached by path and
/// last-write time. Invalid configuration means defaults plus one info diagnostic.
module FSharp.CognitiveComplexity.Analyzers.Config

open System
open System.Collections.Concurrent
open System.IO
open System.Text.Json

/// One rule's settings.
type RuleConfig = { Enabled: bool; Limit: int }

/// Settings of all rules.
type Config =
    {
        Fcc001: RuleConfig
        Fcc002: RuleConfig
        Fcc003: RuleConfig
        Fcc004: RuleConfig
    }

/// The defaults of plan §3.
let defaults =
    {
        Fcc001 = { Enabled = true; Limit = 6 } // ADR-011
        Fcc002 = { Enabled = true; Limit = 2 }
        Fcc003 = { Enabled = true; Limit = 5 }
        Fcc004 = { Enabled = true; Limit = 40 }
    }

/// The configuration file name.
[<Literal>]
let FileName = "fcc.json"

/// Largest accepted configuration file, in bytes.
[<Literal>]
let MaxFileBytes = 65536

/// Largest accepted limit.
[<Literal>]
let MaxLimit = 100000

/// The result of loading configuration for a file.
type Loaded =
    {
        Config: Config
        /// The configuration file used, if one was found.
        Path: string option
        /// Why the file was rejected (defaults are used then).
        Error: string option
    }

let private ruleKeys = [ "FCC001"; "FCC002"; "FCC003"; "FCC004" ]

/// Distinct property names of an object, or an error naming the first duplicate.
let private properties (what: string) (element: JsonElement) =
    let props = element.EnumerateObject() |> List.ofSeq
    let names = props |> List.map (fun p -> p.Name)

    match names |> List.countBy id |> List.tryFind (fun (_, n) -> n > 1) with
    | Some(name, _) -> Error $"duplicate key '{name}' in {what}"
    | None -> Ok props

let private parseRule (key: string) (current: RuleConfig) (element: JsonElement) =
    if element.ValueKind <> JsonValueKind.Object then
        Error $"rules.{key} must be an object"
    else
        properties $"rules.{key}" element
        |> Result.bind (fun props ->
            (Ok current, props)
            ||> List.fold (fun acc p ->
                acc
                |> Result.bind (fun rule ->
                    match p.Name with
                    | "enabled" ->
                        match p.Value.ValueKind with
                        | JsonValueKind.True -> Ok { rule with Enabled = true }
                        | JsonValueKind.False -> Ok { rule with Enabled = false }
                        | _ -> Error $"rules.{key}.enabled must be true or false"
                    | "limit" ->
                        match p.Value.ValueKind with
                        | JsonValueKind.Number ->
                            match p.Value.TryGetInt32() with
                            | true, n when n >= 0 && n <= MaxLimit -> Ok { rule with Limit = n }
                            | _ -> Error $"rules.{key}.limit must be a whole number from 0 to {MaxLimit}"
                        | _ -> Error $"rules.{key}.limit must be a number"
                    | other -> Error $"unknown key '{other}' in rules.{key}")))

/// Parses configuration text strictly: an object with optional `rules`, whose keys are rule IDs
/// with optional `enabled` (boolean) and `limit` (0..100000). Anything else is an error.
let parse (text: string) : Result<Config, string> =
    let options =
        JsonDocumentOptions(MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false)

    try
        use doc = JsonDocument.Parse(text, options)
        let root = doc.RootElement

        if root.ValueKind <> JsonValueKind.Object then
            Error "the top level must be an object"
        else
            properties "the top level" root
            |> Result.bind (fun props ->
                (Ok defaults, props)
                ||> List.fold (fun acc p ->
                    acc
                    |> Result.bind (fun config ->
                        match p.Name with
                        | "rules" when p.Value.ValueKind = JsonValueKind.Object ->
                            properties "rules" p.Value
                            |> Result.bind (fun rules ->
                                (Ok config, rules)
                                ||> List.fold (fun acc r ->
                                    acc
                                    |> Result.bind (fun c ->
                                        match r.Name with
                                        | "FCC001" ->
                                            parseRule r.Name c.Fcc001 r.Value
                                            |> Result.map (fun x -> { c with Fcc001 = x })
                                        | "FCC002" ->
                                            parseRule r.Name c.Fcc002 r.Value
                                            |> Result.map (fun x -> { c with Fcc002 = x })
                                        | "FCC003" ->
                                            parseRule r.Name c.Fcc003 r.Value
                                            |> Result.map (fun x -> { c with Fcc003 = x })
                                        | "FCC004" ->
                                            parseRule r.Name c.Fcc004 r.Value
                                            |> Result.map (fun x -> { c with Fcc004 = x })
                                        | other ->
                                            Error
                                                $"""unknown rule '{other}' (expected one of {String.Join(", ", ruleKeys)})""")))
                        | "rules" -> Error "rules must be an object"
                        | other -> Error $"unknown key '{other}'")))
    with
    | :? JsonException as e -> Error $"not valid JSON ({e.Message})"
    | e when not (e :? OutOfMemoryException) -> Error $"it could not be parsed ({e.GetType().Name})"

let private isGitRoot (dir: DirectoryInfo) =
    Directory.Exists(Path.Combine(dir.FullName, ".git"))
    || File.Exists(Path.Combine(dir.FullName, ".git"))

/// The configuration file that applies to a directory: the nearest `fcc.json` from the directory up
/// to the first directory that contains `.git`. Outside a git repository, and for UNC paths, there
/// is none: configuration is only taken from inside the repository being analyzed.
let find (directory: string) : string option =
    if directory.StartsWith(@"\\") || directory.StartsWith("//") then
        None
    else
        let rec go (dir: DirectoryInfo) (found: string option) =
            if isNull dir then
                None
            elif dir.Attributes.HasFlag FileAttributes.ReparsePoint then
                // A linked directory could lead outside the repository: no configuration.
                None
            else
                let found =
                    match found with
                    | Some _ -> found
                    | None ->
                        let candidate = Path.Combine(dir.FullName, FileName)
                        if File.Exists candidate then Some candidate else None

                if isGitRoot dir then found else go dir.Parent found

        go (DirectoryInfo directory) None

/// Longest rejection reason kept (reasons can quote keys from the file).
[<Literal>]
let MaxReasonLength = 200

let private truncate (reason: string) =
    if reason.Length > MaxReasonLength then
        reason.Substring(0, MaxReasonLength) + "…"
    else
        reason

/// Reads and parses one configuration file. Only a non-empty regular file that is not a link is
/// opened, so a FIFO or device (size 0) is never opened and cannot block; the read is bounded.
let read (path: string) : Result<Config, string> =
    let result =
        try
            let info = FileInfo path

            if
                not (isNull info.LinkTarget)
                || info.Attributes.HasFlag FileAttributes.ReparsePoint
            then
                Error "it is a link; only a regular file is read"
            elif info.Length = 0L then
                Error "it is empty or not a regular file"
            elif info.Length > int64 MaxFileBytes then
                Error $"the file is larger than {MaxFileBytes / 1024} KB"
            else
                use stream =
                    new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)

                let buffer = Array.zeroCreate<byte>(MaxFileBytes + 1)
                let mutable total = 0
                let mutable read = -1

                while read <> 0 && total <= MaxFileBytes do
                    read <- stream.Read(buffer, total, buffer.Length - total)
                    total <- total + read

                if total > MaxFileBytes then
                    Error $"the file is larger than {MaxFileBytes / 1024} KB"
                else
                    parse (Text.Encoding.UTF8.GetString(buffer, 0, total).TrimStart('\uFEFF'))
        with e when not (e :? OutOfMemoryException) ->
            Error $"it could not be read ({e.GetType().Name})"

    result |> Result.mapError truncate

/// Most configuration files kept in the cache; it is cleared when full.
[<Literal>]
let MaxCacheEntries = 1000

let private cache =
    ConcurrentDictionary<string, DateTime * int64 * Result<Config, string>>()

/// The configuration for an analyzed file (cached by configuration path and last-write time).
let load (analyzedFile: string) : Loaded =
    let directory =
        try
            Path.GetDirectoryName(Path.GetFullPath analyzedFile)
        with _ ->
            null

    match
        (if String.IsNullOrEmpty directory then
             None
         else
             find directory)
    with
    | None ->
        {
            Config = defaults
            Path = None
            Error = None
        }
    | Some path ->
        let result =
            try
                let info = FileInfo path
                let stamp = info.LastWriteTimeUtc, info.Length

                match cache.TryGetValue path with
                | true, (time, length, cached) when (time, length) = stamp -> cached
                | _ ->
                    let parsed = read path

                    if cache.Count >= MaxCacheEntries then
                        cache.Clear()

                    cache[path] <- (fst stamp, snd stamp, parsed)
                    parsed
            with e when not (e :? OutOfMemoryException) ->
                Error $"it could not be read ({e.GetType().Name})"

        match result with
        | Ok config ->
            {
                Config = config
                Path = Some path
                Error = None
            }
        | Error reason ->
            {
                Config = defaults
                Path = Some path
                Error = Some reason
            }
