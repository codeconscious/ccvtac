namespace CCVTAC.Main.Downloading

open CCVTAC.Main
open CCVTAC.Main.ExternalTools
open CCVTAC.Main.Settings.Settings
open CCFSharpUtils.Text
open FSharpPlus
open System

module Updater =

    let successExitCode = 0

    /// Splits the configured update command into its tool name and arguments.
    /// Empty entries are removed, so repeated spaces are harmless.
    let private splitCommand (command: string) : string list =
        command.Split([| ' ' |], StringSplitOptions.RemoveEmptyEntries)
        |> List.ofArray

    let run (printer: Printer) userSettings : unit =
        if String.hasNoText userSettings.DownloaderUpdateCommand then
            printer.Info "No downloader update command provided, so will skip updating."
        else
            let outcome =
                match splitCommand userSettings.DownloaderUpdateCommand with
                | tool :: args ->
                    ToolSettings.create tool args userSettings.WorkingDirectory
                    >>= fun settings -> Runner.runTool printer settings []
                | [] ->
                    Error "No downloader update command could be parsed."

            match outcome with
            | Ok details ->
                if details.ExitCode <> successExitCode then
                    printer.Warning <|
                        match details.Error with
                        | Some message -> $"Update completed with minor issues: {message}"
                        | None         ->  "Update completed with unspecified minor issues."
            | Error message ->
                printer.Error $"Update failure: {message}"
