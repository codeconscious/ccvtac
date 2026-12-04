namespace CCVTAC.Main.ExternalTools

open System.IO
open System.ComponentModel
open System.Diagnostics
open CCVTAC.Main
open CCFSharpUtils.Text
open Startwatch.Library
open FSharpPlus

module Runner =

    type ToolResult = { ExitCode: int; Error: string option }

    [<Literal>]
    let private successExitCode = 0

    let private isSuccessExitCode otherSuccessExitCodes exitCode =
        List.contains exitCode (successExitCode :: otherSuccessExitCodes)

    let private buildStartInfo (toolSettings: ToolSettings) =
        let psi = ProcessStartInfo(ToolSettings.tool toolSettings)

        for arg in ToolSettings.args toolSettings do
            psi.ArgumentList.Add arg

        psi.WorkingDirectory <- ToolSettings.workingDirectory toolSettings
        psi.UseShellExecute <- false
        psi.RedirectStandardOutput <- false
        psi.RedirectStandardError <- true
        psi.CreateNoWindow <- true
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

    /// Calls an external application.
    /// <param name="printer">Receives progress information about the tool's execution.</param>
    /// <param name="toolSettings">Settings governing the tool, its arguments, and its working directory.</param>
    /// <param name="otherSuccessExitCodes">Additional exit codes, other than 0, that can be treated as non-failures.</param>
    let runTool
        (printer: Printer)
        (toolSettings: ToolSettings)
        (otherSuccessExitCodes: int list)
        : Result<ToolResult, string> =

        let watch = Watch()
        let tool = ToolSettings.tool toolSettings
        let args = ToolSettings.args toolSettings |> String.concat " "
        printer.Info $"Running {tool} using `{tool} {args}`..."

        buildStartInfo toolSettings
        |> tryStart
        >>= fun proc ->
            use _ = proc
            let rawError = proc.StandardError.ReadToEnd()

            proc.WaitForExit()
            printer.Info $"{tool} finished in {watch.ElapsedFriendly}."

            let maybeError = String.toOption rawError

            if isSuccessExitCode otherSuccessExitCodes proc.ExitCode then
                Ok { ExitCode = proc.ExitCode
                     Error    = maybeError }
            else
                match maybeError with
                | Some err -> Error $"%s{tool} exited with code %d{proc.ExitCode}: %s{err}."
                | None     -> Error $"%s{tool} exited with code %d{proc.ExitCode}."
