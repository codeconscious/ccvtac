namespace CCVTAC.Main.IoUtilities

open Files
open CCVTAC.Main
open CCFSharpUtils
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open FSharpPlus
open System.IO

module Directories =

    [<Literal>]
    let private allFilesSearchPattern = "*"

    [<Literal>]
    let maxFilesToShow = 10

    /// Counts the number of audio files in a directory.
    let audioFileCount includedExtensions dirName =
        DirectoryInfo(dirName).EnumerateFiles()
        |> Seq.filter (fun f -> List.contains' f.Extension includedExtensions)
        |> Seq.length

    /// Returns the filenames in a given directory, optionally ignoring specific filenames.
    let private getDirectoryFileNames dirName ignoreFilesOpt : Result<string array, string> =
        let ignoreFiles : string list =
            defaultArg ignoreFilesOpt []
            |> Seq.distinct
            |> Seq.toList

        ofTry (fun _ ->
            Directory.GetFiles(dirName, allFilesSearchPattern, EnumerationOptions())
            |> Array.filter (fun filePath -> not (ignoreFiles |> List.exists filePath.EndsWith)))

    let deleteAllFiles workingDirectory : Result<OutcomeCounts option, string> =
        let delete fileNames =
            if Seq.isEmpty fileNames then
                None
            else
                let successes, failures = ResizeArray<string>(), ResizeArray<string>()

                for fileName in fileNames do
                    try
                        File.Delete fileName
                        successes.Add $"• {fileName}"
                    with exn ->
                        failures.Add $"• Error deleting \"{fileName}\": {exn.Message}"

                Some { Successes = List.ofSeq successes
                       Failures  = List.ofSeq failures }

        delete <<| getDirectoryFileNames workingDirectory None

    let printDeletionOutcomes (printer: Printer) outcome : unit =
        match outcome with
        | None ->
            printer.Info "No files for deletion found."
        | Some counts ->
            printer.Info $"Deleted {countFiles counts.Successes.Length}."
            counts.Successes |> List.iter printer.Debug

            if List.isNotEmpty counts.Failures then
                printer.Error $"{countFiles counts.Failures.Length} could not be deleted:"
                counts.Failures |> List.iter printer.Error

    let warnIfAnyFiles showMax dirName : Result<unit, string> =
        monad {
            let! fileNames = getDirectoryFileNames dirName None

            if Array.isNotEmpty fileNames then
                let total = fileNames.Length
                let header = $"""Found {String.plur' "leftover temporary file" S total} in "{dirName}":"""

                let items =
                    fileNames
                    |> Array.sort
                    |> Array.truncate showMax
                    |> Array.map (sprintf "• %s")
                    |> List.ofArray

                let footer =
                    if total > showMax
                    then [ $"... plus {total - showMax} more." ]
                    else []

                return!
                    [ [ header ]; items; footer ]
                    |> List.concat
                    |> String.concatNL
                    |> Error
        }

    /// Ensures the specified directory exists, including creation of it if necessary.
    let ensureDirectoryExists dirName : Result<DirectoryInfo, string> =
        try
            dirName
            |> Path.GetFullPath
            |> Directory.CreateDirectory
            |> Ok
        with exn ->
            Error $"Error accessing or creating directory \"{dirName}\": {exn.Message}"
