namespace CCVTAC.Main.PostProcessing.Tagging

open CCVTAC.Main.IoUtilities
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open FSharpPlus
open FSharpPlus.Data
open System.IO
open System.Text.RegularExpressions

/// Contains the names of all files related to tagging audio files.
type TaggingSet =
    private
        { VideoId:    string
          AudioFiles: string list
          JsonFile:   string
          ImageFile:  string }

module TaggingSet =
    // Accessors
    let videoId t    = t.VideoId
    let audioFiles t = t.AudioFiles
    let jsonFile t   = t.JsonFile
    let imageFile t  = t.ImageFile

    let allFiles t =
        t.AudioFiles @ [t.JsonFile; t.ImageFile]

    // Regex group 0 is the full filename, and group 1 contains the video ID.
    let videoIdRgx =
        Regex(@".+\[([\w\-]{11})\](?:.*)?\.(\w+)", RegexOptions.Compiled)

    let private create v a j i =
        { VideoId    = v
          AudioFiles = a
          JsonFile   = j
          ImageFile  = i }

    let private createValidated (videoId, fileNames) : Validation<string NonEmptyList, TaggingSet> =

#nowarn FS3261 // For IDEs only, which emit a null warning in createValidated, though compilation itself is fine.
        let hasSupportedAudioExt (fileName: string) =
            match Path.GetExtension fileName with
            | ext when String.hasText ext ->
                Files.audioFileExts |> List.containsIgnoreCase ext
            | _ ->
                false
#warnon FS3261

        let audioFiles = fileNames |> List.filter hasSupportedAudioExt
        let jsonFiles  = fileNames |> Files.filterByExt Files.jsonFileExt
        let imageFiles = Files.imageFileExts
                         |> List.collect (fun ext -> fileNames |> Files.filterByExt ext)

        applicative {
            let! a = List.ensureNotEmptyV audioFiles
                         $"No supported audio files found for video ID {videoId}."
            and! j = List.ensureOneV jsonFiles
                         $"No JSON file found for video ID {videoId}."
                         $"Multiple JSON files found for video ID {videoId}."
            and! i = List.ensureOneV imageFiles
                         $"No image file found for video ID {videoId}."
                         $"Multiple image files found for video ID {videoId}."
            return create videoId a j i
        }

    /// Creates a collection of TaggingSets from a collection of file paths related to video IDs.
    /// Irrelevant files are ignored. Validation errors are accumulated and returned in an Error.
    let createSets filePaths : Result<TaggingSet list, string list> =
        if Seq.isEmpty filePaths then
            Error [ "No file paths to create a tagging set were provided." ]
        else
            let relevantFileInfo fileName =
                fileName
                |> Rgx.tryMatch videoIdRgx
                |> Option.map (fun m -> {| FileName = m.Groups[0].Value
                                           VideoId  = m.Groups[1].Value |} )

            let results =
                filePaths
                |> List.ofSeq
                |> List.choose relevantFileInfo
                |> List.groupBy _.VideoId
                |> List.map (fun (videoId, infos) ->
                    createValidated (videoId, infos |> List.map _.FileName))

            let errors =
                results
                |> List.collect (function
                    | Failure errs -> NonEmptyList.toList errs
                    | Success _    -> [])

            if List.isEmpty errors then
                results
                |> List.choose (function
                    | Success taggingSet -> Some taggingSet
                    | Failure _ -> None)
                |> Ok
            else
                Error errors
