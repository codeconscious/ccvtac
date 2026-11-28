namespace CCVTAC.Main

open CCVTAC.Main.Orchestrator
open CCVTAC.Main.Settings
open CCVTAC.Main.Settings.Settings
open Settings.IO
open CCFSharpUtils.Collections
open System
open System.IO

module Program =

    let private helpFlags = [| "-h"; "--help" |]
    let private settingsFileFlags = [| "-s"; "--settings" |]

    type ExitCodes =
        | Success = 0
        | ArgError = 1
        | OperationError = 2

    type private Command =
        | ShowHelp
        | Run of settingsFile: FileInfo
        | Invalid of reason: string

    let private parse args =
        match args with
        | [| flag; path |] when Array.containsIgnoreCase flag settingsFileFlags ->
            Run (FileInfo path)
        | [| flag; _ |] ->
            Invalid $"Unrecognized flag '{flag}'."
        | _ ->
            ShowHelp

    let private registerCancelHandler (printer: Printer) : unit =
        // Exits with error code 130, meaning termination by SIGINT (Ctrl‑C).
        Console.CancelKeyPress.Add(fun _ ->
            printer.Warning("Quitting by request.", PrintOptions.DefaultWithLineBefore))

    let private run (printer: Printer) (settingsFile: FileInfo) : int =
        if not settingsFile.Exists then
            match writeDefaultFile settingsFile with
            | Ok msg ->
                printer.Info msg
                ExitCodes.Success
            | Error err ->
                printer.Error err
                ExitCodes.OperationError
        else
            match read settingsFile with
            | Error err ->
                printer.Error err
                ExitCodes.ArgError
            | Ok settings ->
                printer.Info "Settings loaded OK."
                printer.PrintTable (toTable settings)
                printer.ShowDebug(not settings.QuietMode)

                registerCancelHandler printer

                try
                    match Orchestrator.start printer settings with
                    | QuitDueToErrors errors ->
                        match errors with
                        | []    -> printer.Error  "Quitting due to an unspecified, unrecoverable error."
                        | [err] -> printer.Error $"Quitting due to an unrecoverable error: {err}"
                        | errs  -> "Quitting due to unrecoverable errors:" :: errs
                                   |> List.iter printer.Error
                        ExitCodes.OperationError
                    | _ -> ExitCodes.Success
                with exn ->
                    printer.Critical $"Quitting due to an unexpected, fatal error: {exn.Message}"
                    printer.WriteException exn
                    printer.Info "Please help improve this tool by reporting this error \
                                  with any relevant data (URLs, settings, etc.) at \
                                  https://github.com/codeconscious/ccvtac/issues."
                    ExitCodes.OperationError
        |> int

    [<EntryPoint>]
    let main args : int =
        let printer = Printer(showDebug = true)

        match parse args with
        | ShowHelp ->
            printer.Info Help.helpText
            int ExitCodes.Success
        | Invalid reason ->
            printer.Error reason
            printer.Info Help.helpText
            int ExitCodes.ArgError
        | Run settingsPath ->
            run printer settingsPath
