namespace CCVTAC.Main.ExternalTools

open CCVTAC.Main
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open Startwatch.Library
open System
open System.Diagnostics

module Runner =

    type ToolResult = { ExitCode: int; Error: string option }

    [<Literal>]
    let private authenticSuccessExitCode = 0

    let private isSuccessExitCode (otherSuccessExitCodes: int list) (exitCode: int) =
        List.contains exitCode (authenticSuccessExitCode :: otherSuccessExitCodes)

    /// Calls an external application.
    /// <param name="settings">Tool settings for execution</param>
    /// <param name="otherSuccessExitCodes">Additional exit codes, other than 0, that can be treated as non-failures</param>
    /// <param name="printer"></param>
    let runTool (printer: Printer) toolSettings otherSuccessExitCodes : Result<ToolResult, string> =
        let watch = Watch()
        printer.Info $"Running {toolSettings.CommandWithArgs}..."

        let command =
            toolSettings.CommandWithArgs.Split([|' '|], 2)
            |> fun arr -> {| Tool = arr[0]
                             Args = if Array.hasMultiple arr then arr[1] else String.Empty |}

        let processStartInfo = ProcessStartInfo command.Tool
        processStartInfo.Arguments <- command.Args
        processStartInfo.RedirectStandardOutput <- false
        processStartInfo.RedirectStandardError <- true
        processStartInfo.CreateNoWindow <- true
        processStartInfo.WorkingDirectory <- toolSettings.WorkingDirectory

        match Process.Start processStartInfo with
        | Null ->
            Error $"Could not locate or start {command.Tool}."
        | NonNull proc ->
            let error = proc.StandardError.ReadToEnd()

            proc.WaitForExit()
            printer.Info $"{command.Tool} finished in {watch.ElapsedFriendly}."

            let maybeError = String.toOption error

            if isSuccessExitCode otherSuccessExitCodes proc.ExitCode then
                Ok { ExitCode = proc.ExitCode
                     Error    = maybeError }
            else
                match maybeError with
                | Some err -> Error $"%s{command.Tool} exited with code %d{proc.ExitCode}: %s{err}."
                | None     -> Error $"%s{command.Tool} exited with code %d{proc.ExitCode}."
