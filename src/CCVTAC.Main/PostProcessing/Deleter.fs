namespace CCVTAC.Main.PostProcessing

open CCVTAC.Main
open CCVTAC.Main.IoUtilities.Files
open System.IO

module Deleter =
    let private getCollectionFiles
        (collectionMetadata: CollectionMetadata option)
        (workDir: string)
        : Result<string array, string> =

        match collectionMetadata with
        | None -> Ok [||]
        | Some metadata ->
            try Ok (Directory.GetFiles(workDir, $"*{metadata.Id}*"))
            with exn -> Error $"Error collecting filenames: {exn.Message}"

    let private deleteAll  (printer: Printer) (fileNames: string array) : unit =
        fileNames
        |> Array.iter (fun fileName ->
            try
                File.Delete fileName
                printer.Debug $"• Deleted \"{fileName}\""
            with
            | ex -> printer.Error $"• Deletion error: {ex.Message}"
        )

    let run
        (printer: Printer)
        (taggingSetFileNames: string seq)
        (collectionMetadata: CollectionMetadata option)
        (workDir: string)
        : unit =

        let collectionFileNames =
            match getCollectionFiles collectionMetadata workDir with
            | Ok files ->
                printer.Debug $"""Found {countFiles' "collection" files.Length}."""
                files
            | Error err ->
                printer.Warning err
                [||]

        let allFileNames =
            Seq.concat [taggingSetFileNames; collectionFileNames]
            |> Seq.toArray

        if Array.isEmpty allFileNames then
            printer.Warning "No files to delete were found."
        else
            printer.Debug $"""Deleting {countFiles' "temporary" allFileNames.Length}..."""
            deleteAll printer allFileNames
            printer.Info "Deleted temporary files."
