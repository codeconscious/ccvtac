namespace CCVTAC.Main.Downloading

open CCVTAC.Main
open CCVTAC.Main.ExternalTools
open CCVTAC.Main.ExternalTools.Runner
open CCVTAC.Main.Settings.Settings
open CCFSharpUtils.Text
open FSharpPlus

module Updater =

    [<Literal>]
    let private successExitCode = 0

    let private parseCommand (command: string) =
        match String.splitOnSpaces command with
        | tool :: args -> Ok (tool, args)
        | []           -> Error "No downloader update command could be parsed."

    // TODO: Rewire to use elsewhere too. Otherwise, it's overkill.
    let private (|Clean|Warned|Failed|) (outcome: Result<ToolResult, string>) =
        match outcome with
        | Ok { ExitCode = code } when code = successExitCode -> Clean
        | Ok { ExitCode = code; Error = messageOpt }         -> Warned (code, messageOpt)
        | Error message                                      -> Failed message

    let private printOutcome (printer: Printer) outcome : unit =
        match outcome with
        | Clean                        -> printer.Debug    "Update successful."
        | Warned (code, Some message)  -> printer.Warning $"Update completed with minor issues (exit code {code}): {message}"
        | Warned (code, None)          -> printer.Warning $"Update completed with unspecified minor issues (exit code {code})."
        | Failed message               -> printer.Error   $"Update failure: {message}"

    let run (printer: Printer) userSettings : unit =
        if String.hasNoText userSettings.DownloaderUpdateCommand then
            printer.Info "No downloader update command provided, so will skip updating."
        else
            monad {
                let! (tool, args) = parseCommand userSettings.DownloaderUpdateCommand
                let! settings = ToolSettings.create tool args userSettings.WorkingDirectory MainTask
                return! Runner.runTool printer settings []
            }
            |> printOutcome printer
