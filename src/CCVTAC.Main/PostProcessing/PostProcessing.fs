namespace CCVTAC.Main.PostProcessing

open CCVTAC.Main
open CCVTAC.Main.IoUtilities
open CCVTAC.Main.PostProcessing.Tagging
open CCVTAC.Main.PostProcessing.Tagging.TaggingSet
open CCVTAC.Main.Settings.Settings
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open Startwatch.Library
open System.IO
open System.Linq
open System.Text.Json
open System.Text.RegularExpressions

module PostProcessor =

    let private collectionMetadataRegex =
        Regex(@"(?<=\[)[\w\-]{17,}(?=\]\.info.json)", RegexOptions.Compiled)

    let private isCollectionMetadataMatch (path: string) : bool =
        collectionMetadataRegex.IsMatch path

    let private getCollectionJson workDirName : Result<CollectionMetadata, string> =
        try
            let fileNames =
                Directory.GetFiles workDirName
                |> Seq.filter isCollectionMetadataMatch
                |> Set.ofSeq

            if Seq.isEmpty fileNames then
                Error "No relevant files found."
            elif Seq.hasMultiple fileNames then
                Error "Unexpectedly found more than one relevant file, so none will be processed."
            else
                let fileName = fileNames.Single()
                let json = File.ReadAllText fileName
                match JsonSerializer.Deserialize<CollectionMetadata> json with
                | Null -> Error $"Deserialized collection metadata for \"{fileName}\" was null."
                | NonNull parsed -> Ok parsed
        with
        | ex -> Error ex.Message

    let private generateTaggingSets dir : Result<TaggingSet list, string> =
        try
            let taggingSets = createSets <| Directory.GetFiles dir
            match taggingSets with
            | Ok ts -> Ok ts
            | Error errMsgs ->
                $"Error(s) creating tagging sets in working directory \"{dir}\"" :: errMsgs
                |> String.concatNL
                |> Error
        with exn ->
            Error $"Error reading working files in \"{dir}\" for tagging set creation: {exn.Message}"

    let run (printer: Printer) settings mediaType : unit =
        let watch = Watch()
        let workDir = settings.WorkingDirectory

        printer.Info "Starting post-processing..."

        match generateTaggingSets workDir with
        | Error _ ->
            printer.Error $"No tagging sets were generated for directory {workDir}, so tagging cannot be done."
        | Ok taggingSets ->
            let collectionJson =
                match getCollectionJson workDir with
                | Error e ->
                    printer.Debug $"No playlist or channel metadata found: {e}"
                    None
                | Ok cm ->
                    printer.Debug "Found playlist/channel metadata."
                    Some cm

            if settings.EmbedImages then
                ImageProcessor.run printer workDir

            match Tagger.run printer settings taggingSets collectionJson mediaType with
            | Ok msg ->
                printer.Info msg
                Renamer.run printer settings workDir
                Mover.run printer taggingSets collectionJson settings true

                let allTaggingSetFiles = taggingSets |> List.collect allFiles
                Deleter.run printer allTaggingSetFiles collectionJson workDir

                match Directories.warnIfAnyFiles 20 workDir with
                | Ok _ -> ()
                | Error err ->
                    printer.Error err
                    printer.Info "Will delete the remaining files..."
                    match Directories.deleteAllFiles workDir with
                    | Ok results -> Directories.printDeletionOutcomes printer results
                    | Error e -> printer.Error e
            | Error err ->
                printer.Error $"Tagging error preventing further post-processing: {err}"

        printer.Info $"Post-processing done in {watch.ElapsedFriendly}."
