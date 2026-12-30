namespace CCVTAC.Main

open CCVTAC.Main.Downloading
open CCVTAC.Main.Downloading.Downloading
open CCVTAC.Main.InputHelper
open CCVTAC.Main.IoUtilities
open CCVTAC.Main.PostProcessing
open CCVTAC.Main.Settings.Settings
open CCVTAC.Main.Settings.Settings.LiveUpdating
open CCFSharpUtils
open CCFSharpUtils.Collections
open CCFSharpUtils.Operators
open CCFSharpUtils.Text
open FSharpPlus
open Startwatch.Library
open System
open System.Globalization

module Orchestrator =

    type NextAction =
        | Continue
        | QuitByRequest
        | QuitDueToErrors of string list

    type BatchResults =
        { NextAction: NextAction
          NewSettings: UserSettings option }

    /// Distinguishes input-level failures (skip and continue) from failures
    /// that should halt the batch.
    type ProcessError =
        | Recoverable of string
        | Fatal of string

    let private errorText error : string =
        match error with
        | Recoverable msg
        | Fatal msg -> msg

    type ToggleSpec =
        { Triggers: string list
          Label: string
          Toggle: UserSettings -> UserSettings
          Read: UserSettings -> bool
          AfterToggle: UserSettings -> unit }

    let summarizeInput (printer: Printer) categorizedInputs (counts: CategoryCounts) : unit =
        if List.hasMultiple categorizedInputs then
            let urlSummary = String.plur' "URL"     S counts[Url]
            let cmdSummary = String.plur' "command" S counts[Command]

            printer.Info <|
                match counts[Url], counts[Command] with
                | u, c when forall Num.isPos [u; c] -> $"Batch of {urlSummary} and {cmdSummary} entered:"
                | u, _ when Num.isPos u             -> $"Batch of {urlSummary} entered:"
                | _, c when Num.isPos c             -> $"Batch of {cmdSummary} entered:"
                | _, _                              ->  "No URLs or commands were entered!"

            for input in categorizedInputs do
                printer.Info $" • {input.Text}"

    let processUrl
        (printer: Printer)
        (url: string)
        (settings: UserSettings)
        (history: History)
        (urlInputTime: DateTime)
        (batchSize: int)
        (urlIndex: int)
        : Result<BatchResults, ProcessError> =

        match Directories.warnIfAnyFiles Directories.maxFilesToShow settings.WorkingDirectory with
        | Error message ->
            Error (Fatal message)
        | Ok () ->
            let hasMultiple = batchSize > 1

            if hasMultiple then
                let options = PrintOptions.DefaultWithLineBefore
                let message = $"Processing URL %d{urlIndex} of %d{batchSize}..."
                printer.Info(message, options)

            let jobWatch = Watch()

            match mediaTypeWithIds url with
            | Error errMsg ->
                Error (Recoverable $"URL parse error: {errMsg}")
            | Ok mediaType ->
                printer.Info(
                    $"{typeName mediaType} URL '{url}' detected.",
                    if hasMultiple
                        then PrintOptions.Default
                        else PrintOptions.DefaultWithLineBefore)

                history.Append(url, urlInputTime, printer)

                let downloadResult = Downloader.run printer mediaType settings

                match downloadResult with
                | Error errs ->
                    let groupedErrs =
                        errs
                        |> List.map (sprintf "Download error: %s")
                        |> String.concatNL
                    Error (Recoverable groupedErrs)
                | Ok message ->
                    printer.Debug "Download successful."
                    printer.Info message
                    PostProcessor.run printer settings mediaType

                    let groupClause =
                        if hasMultiple
                        then $" (URL %d{urlIndex} of %d{batchSize})"
                        else String.Empty

                    printer.Info $"Processed '{url}'{groupClause} in {jobWatch.ElapsedFriendly}."
                    Ok { NextAction = Continue; NewSettings = None }

    let summarizeToggle settingName setting : string =
        let state = if setting then "ON" else "OFF"
        $"{settingName} toggled to {state} for this session."

    let summarizeUpdate settingName setting : string =
        $"%s{settingName} updated to \"%s{setting}\" for this session."

    let private extractCommandValue (prefix: string) (command: string) : string =
        command.Substring(prefix.Length).Trim()

    let private toggleSpecs (printer: Printer) : ToggleSpec list =
        [ { Triggers = Commands.splitChapterToggles
            Label = "Split Chapters"
            Toggle = toggleSplitChapters
            Read = _.SplitChapters
            AfterToggle = ignore }

          { Triggers = Commands.embedImagesToggles
            Label = "Embed Images"
            Toggle = toggleEmbedImages
            Read = _.EmbedImages
            AfterToggle = ignore }

          { Triggers = Commands.quietModeToggles
            Label = "Quiet Mode"
            Toggle = toggleQuietMode
            Read = _.QuietMode
            AfterToggle = fun s -> printer.ShowDebug(not s.QuietMode) } ]

    let processCommand printer command settings (history: History) : Result<BatchResults, ProcessError> =
        let checkCommand = List.contains' command

        let maybeToggle = toggleSpecs printer
                          |> List.tryFind (fun spec -> checkCommand spec.Triggers)

        let commandResult =
            match maybeToggle with
            | Some spec ->
                let newSettings = spec.Toggle settings
                let message = summarizeToggle spec.Label (spec.Read newSettings)
                let options = PrintOptions.DefaultWithLineBefore
                printer.Info(message, options)
                spec.AfterToggle newSettings
                Ok { NextAction = Continue; NewSettings = Some newSettings }

            | None ->
                if String.equals' Commands.helpCommand command then
                    for pair in Commands.summary do
                        printer.Info pair.Key
                        printer.Info $"    {pair.Value}"
                    Ok { NextAction = Continue; NewSettings = None }

                elif checkCommand Commands.quitCommands then
                    Ok { NextAction = QuitByRequest; NewSettings = None }

                elif checkCommand Commands.history then
                    history.ShowRecent printer
                    Ok { NextAction = Continue; NewSettings = None }

                elif checkCommand Commands.updateDownloader then
                    Updater.run printer settings
                    Ok { NextAction = Continue; NewSettings = None }

                elif checkCommand Commands.settingsSummary then
                    printer.PrintTable (toTable settings)
                    Ok { NextAction = Continue; NewSettings = None }

                elif command |> String.startsWith' Commands.updateAudioFormatPrefix then
                    let format =
                        command
                        |> extractCommandValue Commands.updateAudioFormatPrefix
                        |> _.ToLowerInvariant()

                    if String.hasNoText format then
                        Error "Append one or more supported audio formats separated by commas (e.g., \"m4a,opus,best\")."
                    else
                        monad {
                            let! newSettings = tryUpdateAudioFormat settings format
                            let audioFormats = String.Join(", ", newSettings.AudioFormats)
                            printer.Info <| summarizeUpdate "Audio Formats" audioFormats
                            { NextAction = Continue; NewSettings = Some newSettings }
                        }

                elif command |> String.startsWith' Commands.updateAudioQualityPrefix then
                    let inputQuality = extractCommandValue Commands.updateAudioQualityPrefix command
                    let rangeMsg = $"Audio quality must be a number between %d{audioQualityLimit} (lowest) and 0 (highest)."

                    match Byte.TryParse(inputQuality, NumberStyles.None, CultureInfo.InvariantCulture) with
                    | true, quality when quality <= audioQualityLimit ->
                        monad {
                            let! newSettings = tryUpdateAudioQuality settings quality
                            printer.Info <| summarizeUpdate "Audio Quality" (newSettings.AudioQuality.ToString())
                            { NextAction = Continue; NewSettings = Some newSettings }
                        }
                    | _ -> Error rangeMsg
                else
                    Error $"\"{command}\" is not a valid command. Enter \"%c{Commands.prefix}help\" to see a list of commands."

        commandResult |!! Recoverable

    /// Processes a single user request, from input to downloading and file post-processing.
    let processBatch
        (printer: Printer)
        (inputs: CategorizedInput list)
        (categoryCounts: CategoryCounts)
        (settings: UserSettings)
        (resultTracker: ResultTracker)
        (history: History)
        : BatchResults =

        let inputTime = DateTime.Now
        let batchWatch = Watch()

        let printSleepCountdown currentSettings =
            let seconds = currentSettings.SleepSecondsBetweenURLs
            let secondsMsg secs = String.plur' "second" S secs
            let sleptMsg =
                sleep
                    (fun remainingSeconds -> $"Sleeping for {secondsMsg remainingSeconds}...")
                    (fun totalSeconds     -> $"Slept for {secondsMsg totalSeconds}.")
                    seconds
            let options = PrintOptions.DefaultWithLineBefore
            printer.Info(sleptMsg, options)

        let processInput settings inputCategory text urlPosition : Result<BatchResults, ProcessError> =
            match inputCategory with
            | Command -> processCommand printer text settings history
            | Url -> processUrl printer text settings history inputTime categoryCounts[Url] urlPosition

        let deleteLeftoverFiles dirName : Result<string option, string> =
            match Directories.warnIfAnyFiles Directories.maxFilesToShow dirName with
            | Ok () -> Ok None
            | Error msg ->
                printer.Warning msg
                Directories.deleteAllFiles dirName
                |>> fun outcome ->
                        Directories.printDeletionOutcomes printer outcome
                        Some "Files deleted successfully."
                |!! sprintf "Error deleting leftover files after download: %s"

        let rec loop inputs settings nextAction' index urlPosition : NextAction * UserSettings * int =
            match inputs with
            | input :: remainingInputs when nextAction' = Continue ->
                let processResult = processInput settings input.Category input.Text urlPosition

                if input.Category.IsUrl then
                    resultTracker.RegisterResult(
                        input.Text,
                        processResult |!! lmap errorText List.singleton)

                match processResult with
                | Error (Fatal error) ->
                    (QuitDueToErrors [error], settings, index)
                | _ ->
                    processResult |> Result.iterError (lmap errorText printer.Error)

                    let cleanupResult =
                        if input.Category.IsUrl
                        then deleteLeftoverFiles settings.WorkingDirectory
                        else Ok None

                    match cleanupResult with
                    | Error error ->
                        (QuitDueToErrors [error], settings, index + 1)
                    | Ok message ->
                        message |> Option.iter printer.Debug

                        let isNextUrl = remainingInputs |> tryHead |> exists _.Category.IsUrl
                        if input.Category.IsUrl && isNextUrl then
                            printSleepCountdown settings

                        let updatedSettings, nextAction =
                            match processResult with
                            | Ok result -> defaultArg result.NewSettings settings, result.NextAction
                            | Error _ -> settings, nextAction'

                        // Advance the URL position only when the input was a URL.
                        let nextUrlPosition =
                            if input.Category.IsUrl then urlPosition + 1 else urlPosition

                        loop remainingInputs updatedSettings nextAction (index + 1) nextUrlPosition
            | _ ->
                (nextAction', settings, index)

        let finalNextAction, finalSettings, processedCount =
            loop inputs settings Continue 1 1

        if categoryCounts[Url] > 1 then
            let batchDoneMsg =
                sprintf "Finished with batch of %d URLs in %s."
                    categoryCounts[Url]
                    batchWatch.ElapsedFriendly
            let options = PrintOptions.DefaultWithLineBefore
            printer.Info(batchDoneMsg, options)
            resultTracker.PrintBatchFailures()

        if processedCount <= inputs.Length then
            let unprocessedInputs =
                inputs[processedCount-1..]
                |> List.map (fun x -> $"• {x.Text}")
                |> String.concatNL
            printer.Warning $"Some inputs were not yet processed: {String.nl}{unprocessedInputs}"

        { NextAction = finalNextAction
          NewSettings = Some finalSettings }

    let private isWorkingDirReady (printer: Printer) dirName : Result<unit, string> =
        let emptyDirAndReport dirName =
            Directories.deleteAllFiles dirName
            |>> fun outcomes ->
                Directories.printDeletionOutcomes printer outcomes
                printer.Debug "Files deleted."

        match Directories.warnIfAnyFiles Directories.maxFilesToShow dirName with
        | Ok () -> Ok ()
        | Error error ->
            printer.Error error
            match printer.AskToProceed("Delete leftover temporary files?") with
            | Proceed -> emptyDirAndReport dirName
            | Decline -> Error "Deletion of temporary files was declined."

    let start printer settings : NextAction =
        match isWorkingDirReady printer settings.WorkingDirectory with
        | Error error ->
            QuitDueToErrors [ error; "Cannot continue until the working directory is emptied. Quitting..." ]
        | Ok () ->
            let results = ResultTracker printer
            let history = History(settings.HistoryFile, settings.HistoryDisplayCount)

            let rec repl (settings: UserSettings) : NextAction =
                let input = printer.GetInput prompt
                match splitInputText input with
                | [] ->
                    printer.Error $"Invalid input. Enter only URLs or commands beginning with \"%c{Commands.prefix}\"."
                    repl settings
                | splitInputs ->
                    let categorizedInputs = categorizeInputs splitInputs
                    let categoryCounts = countCategories categorizedInputs

                    summarizeInput printer categorizedInputs categoryCounts

                    let batchResult = processBatch printer categorizedInputs categoryCounts settings results history
                    let nextSettings = defaultArg batchResult.NewSettings settings

                    match batchResult.NextAction with
                    | Continue ->
                        repl nextSettings
                    | action ->
                        results.PrintSessionSummary()
                        action

            repl settings
