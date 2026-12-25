namespace CCVTAC.Main.ExternalTools

open System.IO
open System.ComponentModel
open System.Diagnostics
open CCVTAC.Main
open CCFSharpUtils.Text
open Startwatch.Library
open FSharpPlus

module Runner =

    type ToolResult = {
        ExitCode: int
        Error: string option
    }

    let private isSuccessExitCode customSuccessCodes actualCode =
        let normalSuccessCode = 0
        let allSuccessCodes = normalSuccessCode :: customSuccessCodes
        allSuccessCodes |> List.contains actualCode

    let private buildStartInfo (toolSettings: ToolSettings) =
        let psi =
            ProcessStartInfo(
                FileName = ToolSettings.tool toolSettings,
                WorkingDirectory = ToolSettings.workingDir toolSettings,
                UseShellExecute = false,
                RedirectStandardOutput = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            )

        for arg in ToolSettings.args toolSettings do
            psi.ArgumentList.Add arg

        psi


    let private tryStart (psi: ProcessStartInfo) : Result<Process, string> =
        try
            match Process.Start psi with
            | Null         -> Error $"Could not start {psi.FileName}."
            | NonNull proc -> Ok proc
        with
        | :? Win32Exception as ex ->
            Error $"Could not locate or start {psi.FileName}: {ex.Message}"
        | :? DirectoryNotFoundException as ex ->
            Error $"Working directory for {psi.FileName} does not exist: {ex.Message}"

    let runTool (printer: Printer) toolSettings customSuccessCodes : Result<ToolResult, string> =
        let watch = Watch()

        let toolName = ToolSettings.toolName toolSettings
        printer.Info <| ToolSettings.runSummary toolSettings

        buildStartInfo toolSettings
        |> tryStart
        >>= fun proc ->
            use _ = proc
            let rawError = proc.StandardError.ReadToEnd()

            proc.WaitForExit()
            printer.Info $"{toolName} finished in {watch.ElapsedFriendly}."

            let maybeError = String.toOption rawError

            if isSuccessExitCode customSuccessCodes proc.ExitCode then
                Ok { ExitCode = proc.ExitCode
                     Error    = maybeError }
            else
                match maybeError with
                | Some err -> Error $"{toolName} exited with code %d{proc.ExitCode}: {err}."
                | None     -> Error $"{toolName} exited with code %d{proc.ExitCode}."
