/// Locates files in the repository from the test output directory.
module FSharp.CognitiveComplexity.Tests.Repo

open System
open System.IO

let rec private findUp (dir: DirectoryInfo) =
    if isNull dir then
        failwith "repository root not found"
    elif File.Exists(Path.Combine(dir.FullName, "fsharp-cognitive-complexity.sln")) then
        dir.FullName
    else
        findUp dir.Parent

/// The repository root (the directory holding the solution).
let root = lazy (findUp (DirectoryInfo AppContext.BaseDirectory))
