namespace CCVTAC.Main.Downloading

open CCVTAC.Main
open CCVTAC.Main.ExternalTools.Runner
open CCVTAC.Main.IoUtilities
open CCVTAC.Main.IoUtilities.Directories
open CCVTAC.Main.Downloading.Downloading
open CCVTAC.Main.ExternalTools
open CCVTAC.Main.Settings.Settings
open CCFSharpUtils
open FSharpPlus
open System

module Downloader =

    let maximumFormatPasses = 3

    /// Splits a user-supplied option string on spaces, discarding empty entries.
    /// Quoted values containing spaces are not supported here.
    let private splitOnSpaces (s: string) : string list =
        s.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries) |> List.ofArray

    /// Builds the downloader's argument list. Each element is a single argv entry,
    /// so flags and their values are kept as separate elements.
    let generateDownloadArgs audioFormat userSettings (mediaType: MediaType option) additionalArgs : string list =
        let writeJsonArg = "--write-info-json"

        let formatArgs =
            match audioFormat with
            | None
            | Some "best" -> []
            | Some format -> [ "-f"; format ]

        let args =
            match mediaType with
            | None ->
                [ "--flat-playlist"; writeJsonArg; "--trim-filenames"; "250" ]
            | Some _ ->
                [ "--extract-audio" ]
                @ formatArgs
                @ [ "--audio-quality"; string userSettings.AudioQuality
                    "--write-thumbnail"
                    "--convert-thumbnails"; "jpg"
                    writeJsonArg
                    "--trim-filenames"; "250"
                    "--retries"; "3" ]

        let quietArgs =
            if userSettings.QuietMode then [ "--quiet"; "--no-warnings" ] else []

        let additionalOptionArgs =
            userSettings.DownloaderAdditionalOptions
            |> Option.map splitOnSpaces
            |> Option.defaultValue []

        let mediaSpecificArgs =
            match mediaType with
            | None -> []
            | Some mt ->
                (if userSettings.SplitChapters then [ "--split-chapters" ] else [])
                @ (if isMultiVideo mt then
                       [ "--sleep-interval"; string userSettings.SleepSecondsBetweenDownloads ]
                   else [])
                @ (if isMultiVideo mt && mt.IsStandardPlaylist then
                       [ "-o"
                         "%(uploader).80B - %(playlist).80B - %(playlist_autonumber)s - %(title).150B [%(id)s].%(ext)s"
                         "--playlist-reverse" ]
                   else [])

        args @ quietArgs @ additionalOptionArgs @ mediaSpecificArgs @ defaultArg additionalArgs []

    /// Creates the tool settings for the configured downloader and runs it.
    let private runDownloader (printer: Printer) userSettings args : Result<ToolResult, string> =
        ToolSettings.create userSettings.DownloaderCommand args userSettings.WorkingDirectory
        |> Result.bind (fun settings -> runTool printer settings [ 1 ])

    let wrapUrlInMediaType url : Result<MediaType, string> =
        mediaTypeWithIds url

    let downloadMedia (printer: Printer) mediaType userSettings (PrimaryUrl url)
        : Result<string list, string list> =

        if isMultiVideo mediaType then
            printer.Info "Please wait for multiple videos to be downloaded..."

        let buildErrMsg err maybeSndErr =
            err :: Option.toList maybeSndErr

        let attemptAudioFormat format previousErrors =
            let args = generateDownloadArgs (Some format) userSettings (Some mediaType) (Some [ url ])
            let downloadResult = runDownloader printer userSettings args
            let anyFilesDownloaded = Num.isPos <| audioFileCount Files.audioFileExts userSettings.WorkingDirectory

            match downloadResult, anyFilesDownloaded with
            | Ok result, true ->
                Ok <|
                    $"Successfully downloaded the \"{format}\" format."
                    :: match result.Error with
                       | Some err -> [ $"However, a minor issue was reported: {err}" ]
                       | None -> []
            | Ok result, false ->
                let msg = $"While the downloader finished successfully, no audio files were downloaded in the \"{format}\" format."
                Error (previousErrors @ buildErrMsg msg result.Error)
            | Error err, true ->
                let msg = $"The downloader reported failure for \"{format}\", yet audio files were unexpectedly downloaded!"
                Error (previousErrors @ buildErrMsg msg (Some err))
            | Error err, false ->
                let msg = $"A download error was reported for the \"{format}\" format, and no audio files were downloaded. {err}"
                Error (previousErrors @ [ msg ])

        let rec retryLoop errors passesRemaining formatsRemaining =
            if Num.isZero passesRemaining then
                Error <|
                    errors
                    @ [ $"Gave up after {maximumFormatPasses} passes through the configured audio formats." ]
            else
                match formatsRemaining with
                | [] ->
                    // All formats in this pass were attempted; start another pass.
                    retryLoop errors (passesRemaining - 1) userSettings.AudioFormats
                | format :: remainingFormats ->
                    match attemptAudioFormat format errors with
                    | Ok msgs    -> Ok msgs
                    | Error errs -> retryLoop errs passesRemaining remainingFormats

        match userSettings.AudioFormats with
        | []      -> Error [ "No audio formats are configured." ]
        | formats -> retryLoop [] maximumFormatPasses formats

    let downloadMetadata (printer: Printer) userSettings (SupplementaryUrl url) : Result<string, string list> =
        match url with
        | None -> Ok "No supplementary metadata link found."
        | Some url' ->
            let args = generateDownloadArgs None userSettings None (Some [ url' ])

            match runDownloader printer userSettings args with
            | Ok _      -> Ok "Supplementary metadata download completed OK."
            | Error err -> Error [ $"Supplementary metadata download failed: {err}" ]

    let run (printer: Printer) (mediaType: MediaType) userSettings : Result<string, string list> =
        monad {
            let rawUrls = generateDownloadUrl mediaType
            let urls =
                { Primary = PrimaryUrl rawUrls[0]
                  Metadata = SupplementaryUrl <| if rawUrls.Length = 2 then Some rawUrls[1] else None }
            let! warnings = downloadMedia printer mediaType userSettings urls.Primary
            warnings |> List.iter printer.Info
            let! metadataDownloadResult = downloadMetadata printer userSettings urls.Metadata
            return! Ok metadataDownloadResult
        }
