namespace CCVTAC.Main.PostProcessing.Tagging

open CCVTAC.Main
open CCVTAC.Main.Settings.Settings
open CCVTAC.Main.PostProcessing
open CCVTAC.Main.PostProcessing.Tagging
open CCVTAC.Main.Downloading.Downloading
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open FSharpPlus
open Startwatch.Library
open MetadataUtilities
open System
open System.IO
open System.Text.Json

type TaggedFile = TagLib.File

module Tagger =

    let private parseVideoJson taggingSet : Result<VideoMetadata, string> =
        try
            let json = File.ReadAllText taggingSet.JsonFile
            match json |> JsonSerializer.Deserialize<VideoMetadata> with
            | Null -> Error $"Deserialized JSON was null for \"{taggingSet.JsonFile}\"."
            | NonNull v -> Ok v
        with
        | :? JsonException as exn -> Error $"{exn.Message}{String.nl}{exn.StackTrace}"
        | exn -> Error $"Error reading JSON file \"{taggingSet.JsonFile}\": {exn.Message}."

    /// If a video was split into sub-videos, then the original video is unneeded and should be deleted.
    let private deleteSourceFile (printer: Printer) taggingSet : Result<TaggingSet, string> =
        match taggingSet.AudioFiles with
        | [] ->
            Error "No audio files found in the tagging set."
        | [ _ ] ->
            Ok taggingSet
        | _ ->
            let largestFile =
                taggingSet.AudioFiles
                |> List.map FileInfo
                |> List.sortByDescending _.Length
                |> List.head

            try
                File.Delete largestFile.FullName
                printer.Debug $"Deleted source file \"{largestFile.Name}\""
                Ok { taggingSet with
                       AudioFiles = taggingSet.AudioFiles
                                    |> List.except [largestFile.FullName] }
            with exn ->
                Error $"Error deleting source file \"{largestFile.Name}\": {exn.Message}"

    let private writeImageToFile (printer: Printer) (taggedFile: TaggedFile) imageFilePath =
        if String.hasNoText imageFilePath then
            printer.Error "No image file path was provided, so cannot add an image to the file."
        else
            try
                let pics = Array.zeroCreate<TagLib.IPicture> 1
                pics[0] <- TagLib.Picture imageFilePath
                taggedFile.Tag.Pictures <- pics
                printer.Debug "Image written to file tags OK."
            with exn ->
                printer.Error $"Error writing image to the audio file: {exn.Message}"

    let private releaseYear userSettings videoMetadata : uint32 option =
        if userSettings.IgnoreUploadYearUploaders |> List.contains' videoMetadata.Uploader
        then None
        elif videoMetadata.UploadDate.Length <> 4
        then None
        else UInt32.TryParse(videoMetadata.UploadDate.Substring(0, 4)) |> Option.ofPair

    let private tagSingleFile
        (printer: Printer)
        (settings: UserSettings)
        (videoData: VideoMetadata)
        (audioFilePath: string)
        (imageFilePath: string option)
        (collectionData: CollectionMetadata option)
        : unit =

        let audioFileName = Path.GetFileName audioFilePath
        printer.Debug $"Current audio file: \"{audioFileName}\""

        use taggedFile = TaggedFile.Create audioFilePath
        let patterns = settings.TagDetectionPatterns

        // Title
        if String.hasText videoData.Track then
            printer.Debug $"• Using metadata title \"{videoData.Track}\""
            taggedFile.Tag.Title <- videoData.Track
        else
            match TagDetection.detectTitle videoData (Some videoData.Title) patterns with
            | Some title ->
                printer.Debug $"• Detected title \"{title}\""
                taggedFile.Tag.Title <- title
            | None -> printer.Debug "No title was found."

        // Artists
        if String.hasText videoData.Artist then
            let metadataArtists = videoData.Artist
            let firstArtist = metadataArtists.Split([|", "|], StringSplitOptions.None)[0]
            let diffSummary =
                if firstArtist = metadataArtists
                then String.Empty
                else $" (extracted from \"{metadataArtists}\")"
            taggedFile.Tag.Performers <- [| firstArtist |]
            printer.Debug $"• Using metadata artist \"{firstArtist}\"{diffSummary}"
        else
            match TagDetection.detectArtist videoData None patterns with
            | None -> ()
            | Some artist ->
                printer.Debug $"• Detected artist \"{artist}\""
                taggedFile.Tag.Performers <- [| artist |]

        // Album
        if String.hasText videoData.Album then
            printer.Debug $"• Using metadata album \"{videoData.Album}\""
            taggedFile.Tag.Album <- videoData.Album
        else
            let collectionTitle = collectionData |> Option.map _.Title
            match TagDetection.detectAlbum videoData collectionTitle patterns with
            | None -> ()
            | Some album ->
                printer.Debug $"• Detected album \"{album}\""
                taggedFile.Tag.Album <- album

        // Composers
        match TagDetection.detectComposers videoData patterns with
        | None -> ()
        | Some composers ->
            printer.Debug $"• Detected composer(s) \"{composers}\""
            taggedFile.Tag.Composers <- [| composers |]

        // Track number
        match videoData.PlaylistIndex with
        | None -> ()
        | Some (trackNo: uint32) ->
            printer.Debug $"• Using playlist index of %d{trackNo} for track number"
            taggedFile.Tag.Track <- uint32 trackNo

        // Year
        match videoData.ReleaseYear with
        | Some (year: uint32) ->
            printer.Debug $"• Using metadata release year \"%d{year}\""
            taggedFile.Tag.Year <- year
        | None ->
            let defaultYear = releaseYear settings videoData
            match TagDetection.detectReleaseYear videoData defaultYear patterns with
            | None -> ()
            | Some year ->
                printer.Debug $"• Detected year \"%d{year}\""
                taggedFile.Tag.Year <- year

        // Comment
        taggedFile.Tag.Comment <- generateComment videoData collectionData

        // Artwork embedding
        match imageFilePath with
        | Some path ->
            if settings.EmbedImages
               && settings.DoNotEmbedImageUploaders |> List.doesNotContain videoData.Uploader
            then
                printer.Debug "Embedding artwork..."
                writeImageToFile printer taggedFile path
            else
                printer.Debug "Skipping artwork embedding."
        | None ->
            printer.Debug "Skipping artwork embedding as no artwork was found."

        try
            taggedFile.Save()
            printer.Debug $"Wrote tags to \"{audioFileName}\"."
        with exn ->
            printer.Error $"Failed to save tags: ${exn.Message}"

    let private processTaggingSet
        (printer: Printer)
        (settings: UserSettings)
        (taggingSet: TaggingSet)
        (collectionJson: CollectionMetadata option)
        (embedImages: bool)
        : unit =

        printer.Debug <|
            sprintf "Found %s with resource ID %s."
                (String.plur' "audio file" S taggingSet.AudioFiles.Length)
                taggingSet.VideoId

        match parseVideoJson taggingSet with
        | Ok videoData ->
            match deleteSourceFile printer taggingSet with
            | Error err ->
                printer.Error err
            | Ok finalTaggingSet ->
                let imagePath =
                    if embedImages && List.isNotEmpty finalTaggingSet.AudioFiles
                    then Some finalTaggingSet.ImageFile
                    else None

                for audioPath in finalTaggingSet.AudioFiles do
                    try
                        tagSingleFile printer settings videoData audioPath imagePath collectionJson
                    with exn ->
                        printer.Error $"Error tagging file: {exn.Message}"
        | Error err ->
            printer.Error $"Error deserializing video metadata from \"{taggingSet.JsonFile}\": {err}"

    let run
        (printer: Printer)
        (settings: UserSettings)
        (taggingSets: TaggingSet seq)
        (collectionJson: CollectionMetadata option)
        (mediaType: MediaType)
        : Result<string, string> =

        printer.Debug "Adding file tags..."
        let watch = Watch()

        let embedImages = settings.EmbedImages && isSingleVideo mediaType

        for taggingSet in taggingSets do
            processTaggingSet printer settings taggingSet collectionJson embedImages

        Ok $"Tagging done in {watch.ElapsedFriendly}."
