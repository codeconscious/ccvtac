namespace CCVTAC.Main.Settings

open CCVTAC.Main.IoUtilities.Files
open Spectre.Console
open System
open System.Text.Json.Serialization
open FSharpPlus.Data
open FSharpPlus
open CCFSharpUtils.Collections
open CCFSharpUtils.IO
open CCFSharpUtils.Text

module Settings =

    let audioQualityLimit = 10uy

    type RenamePattern = {
        [<JsonPropertyName("regex")>]           RegexPattern: string
        [<JsonPropertyName("replacePattern")>]  ReplaceWithPattern: string
        [<JsonPropertyName("summary")>]         Summary: string
    }

    type TagDetectionPattern = {
        [<JsonPropertyName("regex")>]        RegexPattern: string
        [<JsonPropertyName("matchGroup")>]   MatchGroup: int
        [<JsonPropertyName("searchField")>]  SearchField: string
        [<JsonPropertyName("summary")>]      Summary: string option
    }

    type TagDetectionPatterns = {
        [<JsonPropertyName("title")>]     Title: TagDetectionPattern list
        [<JsonPropertyName("artist")>]    Artist: TagDetectionPattern list
        [<JsonPropertyName("album")>]     Album: TagDetectionPattern list
        [<JsonPropertyName("composer")>]  Composer: TagDetectionPattern list
        [<JsonPropertyName("year")>]      Year: TagDetectionPattern list
    }

    type UserSettings = {
        [<JsonPropertyName("workingDirectory")>]              WorkingDirectory: string
        [<JsonPropertyName("moveToDirectory")>]               MoveToDirectory: string
        [<JsonPropertyName("historyFile")>]                   HistoryFile: string
        [<JsonPropertyName("historyDisplayCount")>]           HistoryDisplayCount: int
        [<JsonPropertyName("audioFormats")>]                  AudioFormats: string list
        [<JsonPropertyName("audioQuality")>]                  AudioQuality: byte
        [<JsonPropertyName("splitChapters")>]                 SplitChapters: bool
        [<JsonPropertyName("sleepSecondsBetweenDownloads")>]  SleepSecondsBetweenDownloads: uint16
        [<JsonPropertyName("sleepSecondsBetweenURLs")>]       SleepSecondsBetweenURLs: uint16
        [<JsonPropertyName("quietMode")>]                     QuietMode: bool
        [<JsonPropertyName("embedImages")>]                   EmbedImages: bool
        [<JsonPropertyName("doNotEmbedImageUploaders")>]      DoNotEmbedImageUploaders: string list
        [<JsonPropertyName("ignoreUploadYearUploaders")>]     IgnoreUploadYearUploaders: string list
        [<JsonPropertyName("tagDetectionPatterns")>]          TagDetectionPatterns: TagDetectionPatterns
        [<JsonPropertyName("renamePatterns")>]                RenamePatterns: RenamePattern list
        [<JsonPropertyName("normalizationForm")>]             NormalizationForm : string
        [<JsonPropertyName("downloaderCommand")>]             DownloaderCommand : string
        [<JsonPropertyName("downloaderUpdateCommand")>]       DownloaderUpdateCommand : string
        [<JsonPropertyName("downloaderAdditionalOptions")>]   DownloaderAdditionalOptions : string option
    }

    let private defaultSettings =
        {
            WorkingDirectory = String.Empty
            MoveToDirectory = String.Empty
            HistoryFile = String.Empty
            HistoryDisplayCount = 25
            SplitChapters = true
            SleepSecondsBetweenDownloads = 10us
            SleepSecondsBetweenURLs = 15us
            AudioFormats = ["best"]
            AudioQuality = 0uy
            QuietMode = false
            EmbedImages = true
            DoNotEmbedImageUploaders = []
            IgnoreUploadYearUploaders = []
            TagDetectionPatterns = {
                Title = []
                Artist = []
                Album = []
                Composer = []
                Year = []
            }
            RenamePatterns = []
            NormalizationForm = "C" // Recommended for compatibility between Linux and macOS.
            DownloaderCommand = String.Empty
            DownloaderUpdateCommand = String.Empty
            DownloaderAdditionalOptions = None
        }

    let summarize settings : (string * string) list =
        let onOrOff = function
            | true  -> "ON"
            | false -> "OFF"

        /// Pluralizes a string by appending "s" to it.
        let sPlur label count =
            sprintf "%s" <| String.plur' label S count

        let tagDetectionPatternCount (patterns: TagDetectionPatterns) =
            patterns.Title.Length +
            patterns.Artist.Length +
            patterns.Album.Length +
            patterns.Composer.Length +
            patterns.Year.Length

        [
            ("Working directory", settings.WorkingDirectory)
            ("Move-to directory", settings.MoveToDirectory)
            ("History log file", settings.HistoryFile)
            ("Downloader command", settings.DownloaderCommand)
            ("Downloader update command", settings.DownloaderUpdateCommand)
            ("Split video chapters", onOrOff settings.SplitChapters)
            ("Embed images", onOrOff settings.EmbedImages)
            ("Quiet mode", onOrOff settings.QuietMode)
            ("Audio formats", String.Join(", ", settings.AudioFormats))
            ("Audio quality (10 up to 0)", settings.AudioQuality |> sprintf "%d")
            ("Sleep between URLs", settings.SleepSecondsBetweenURLs |> int |> sPlur "second")
            ("Sleep between downloads", settings.SleepSecondsBetweenDownloads |> int |> sPlur "second")
            ("Ignore-upload-year channels", settings.IgnoreUploadYearUploaders.Length |> sPlur "channel")
            ("Do-not-embed-image channels", settings.DoNotEmbedImageUploaders.Length |> sPlur "channel")
            ("Tag-detection patterns", tagDetectionPatternCount settings.TagDetectionPatterns |> sPlur "pattern")
            ("Rename patterns", settings.RenamePatterns.Length |> sPlur "pattern")
        ]

    let toTable settings : Table =
        let table = Table()
        table.Expand() |> ignore
        table.Border <- TableBorder.HeavyEdge
        table.BorderColor(Color.Grey27) |> ignore
        table.AddColumns("Name", "Value") |> ignore
        table.HideHeaders() |> ignore
        table.Columns[1].Width <- 100 // Ensure maximum width.

        for description, value in summarize settings do
            table.AddRow(description, value) |> ignore

        table

    module SettingsValidation =

        let validate settings : Result<UserSettings, string> =
            let check condition errMessage : Validation<string list, unit> =
                if condition
                then Failure [ errMessage ]
                else Success ()

            let checkWorkingDir dirName : Validation<string list, unit> =
                if String.hasNoText dirName then
                    Failure [ "No working directory specified." ]
                elif Dir.dirMissing dirName then
                    Failure [ $"Working directory \"{dirName}\" does not exist." ]
                elif (not << Dir.isEmpty) dirName then
                    Failure [ $"Working directory \"{dirName}\" must be empty, including hidden and system items." ]
                else
                    Success ()

            let checkMoveToDir dir =
                if String.hasNoText dir then
                    Failure [ "No move-to directory specified." ]
                elif Dir.dirMissing dir then
                    Failure [ $"Move-to directory \"{dir}\" does not exist." ]
                else
                    Success ()

            let run =
                let comma化 (xs: string seq) = String.Join(", ", xs)

                let audioFormats = settings.AudioFormats
                let supportedFormats = $"Supported formats: {comma化 supportedAudioFormats}"

                applicative {
                    let! () = checkWorkingDir settings.WorkingDirectory
                    and! () = checkMoveToDir settings.MoveToDirectory
                    and! () =
                        check
                            (settings.AudioQuality > audioQualityLimit)
                            "Audio quality must be in the range 10 (lowest quality) and 0 (highest quality)."
                    and! () =
                        let nf = settings.NormalizationForm
                        let supportedNFs = comma化 supportedNormalizationForms
                        check
                            (not <| List.contains' nf supportedNormalizationForms)
                            $"\"{nf}\" is an invalid Unicode normalization form. Supported forms: {supportedNFs}."
                    and! () =
                        check
                            (List.isEmpty audioFormats)
                            $"No audio formats were provided. {supportedFormats}."
                    and! () =
                        check
                            (List.exists (not << isValidAudioFmt) audioFormats)
                            $"Unsupported audio format(s) found in \"{comma化 audioFormats}\". {supportedFormats}."

                    return settings
                }

            match run with
            | Success validSettings -> Ok validSettings
            | Failure errors        -> Error (String.concatNL errors)

    module IO =
        open SettingsValidation
        open System.IO
        open System.Text.Json
        open System.Text.Unicode
        open System.Text.Encodings.Web

        let deserialize<'a> (json: string) : Result<'a, string> =
            let options = JsonSerializerOptions()
            options.AllowTrailingCommas <- true
            options.ReadCommentHandling <- JsonCommentHandling.Skip
            options.AllowDuplicateProperties <- false
            try
                match JsonSerializer.Deserialize<'a>(json, options) with
                | null -> Error "Could not deserialize the settings JSON."
                | data -> Ok data
            with exn -> Error exn.Message

        let read (file: FileInfo) : Result<UserSettings, string> =
            try
                File.ReadAllText file.FullName
                |> deserialize<UserSettings>
                >>= validate
            with
                | :? FileNotFoundException -> Error $"File \"{file.FullName}\" was not found."
                | :? JsonException as exn  -> Error $"Parse error in \"{file.FullName}\": {exn.Message}"
                | exn -> Error $"Unexpected error reading from \"{file.FullName}\": {exn.Message}"

        let private writeFile (file: FileInfo) settings : Result<string, string> =
            let unicodeEncoder = JavaScriptEncoder.Create UnicodeRanges.All
            let writeIndented = true
            let options = JsonSerializerOptions(WriteIndented = writeIndented, Encoder = unicodeEncoder)

            try
                let json = JsonSerializer.Serialize(settings, options)
                File.WriteAllText(file.FullName, json)
                Ok $"Saved new settings file to \"{file.FullName}\". Please populate it with your desired settings."
            with
                | :? FileNotFoundException ->
                    Error $"File \"{file.FullName}\" was not found."
                | :? JsonException ->
                    Error "Failure parsing user settings to JSON."
                | exn ->
                    Error $"Unexpected error writing \"{file.FullName}\": {exn.Message}"

        let writeDefaultFile (file: FileInfo) : Result<string, string> =
            writeFile file defaultSettings

    module LiveUpdating =
        open SettingsValidation

        let toggleSplitChapters settings =
            { settings with SplitChapters = not settings.SplitChapters }

        let toggleEmbedImages settings =
            { settings with EmbedImages = not settings.EmbedImages }

        let toggleQuietMode settings =
            { settings with QuietMode = not settings.QuietMode }

        let tryUpdateAudioFormat settings (newFormat: string) =
            let updatedSettings = { settings with AudioFormats = newFormat.Split ',' |> List.ofArray }
            validate updatedSettings

        let tryUpdateAudioQuality settings (newQuality: byte) =
            let updatedSettings = { settings with AudioQuality = newQuality }
            validate updatedSettings
