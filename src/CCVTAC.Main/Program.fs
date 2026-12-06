namespace CCVTAC.Main

open CCVTAC.Main.Orchestrator
open CCVTAC.Main.Settings
open CCVTAC.Main.Settings.Settings
open Settings.IO
open CCFSharpUtils.Text
open System
open System.IO

module Program =

    let private newsettingsFlags = [| "-n"; "--new-settings" |]
    let private settingsFlags = [| "-s"; "--settings" |]
    let private helpFlags = [| "-h"; "--help" |]

    type private ExitCodes =
        | Success  = 0
        | ArgError = 1
        | OpError  = 2

    type private Command =
        | Run of settingsFile: FileInfo
        | NewSettings of settingsFile: FileInfo
        | ShowHelp
        | Invalid of reason: string

    let private parse (args: string array) : Command =
        let (|Flag|_|) (flags: string[]) (value: string) =
            if flags |> Array.exists (fun f -> String.equalIgnoreCase f value)
            then Some ()
            else None

        match args with
        | [| Flag settingsFlags; path |]       -> Run (FileInfo path)
        | [| Flag newsettingsFlags; path |]    -> NewSettings (FileInfo path)
        | [| Flag helpFlags |]                 -> ShowHelp
        | [| flag; _ |]                        -> Invalid $"Unrecognized flag '{flag}'."
        | _                                    -> ShowHelp

    let private registerCancelHandler (printer: Printer) : unit =
        // Exits with error code 130, meaning termination by SIGINT (Ctrl‑C).
        Console.CancelKeyPress.Add(fun _ ->
            printer.Warning("Quitting by request.", PrintOptions.DefaultWithLineBefore))

    let newSettings (printer: Printer) (file: FileInfo) : int =
        if file.Exists then
            printer.Error $"The file {file.FullName} already exists and will not be overwritten."
            ExitCodes.ArgError
        else
            match writeDefaultFile file with
            | Ok message ->
                printer.Info message
                ExitCodes.Success
            | Error errText ->
                printer.Error errText
                ExitCodes.OpError
        |> int

    let private run (printer: Printer) (settingsFile: FileInfo) : int =
        if not settingsFile.Exists then
            match writeDefaultFile settingsFile with
            | Ok msg ->
                printer.Info msg
                ExitCodes.Success
            | Error err ->
                printer.Error err
                ExitCodes.OpError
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
                        ExitCodes.OpError
                    | _ -> ExitCodes.Success
                with exn ->
                    printer.Critical $"Quitting due to an unexpected, fatal error: {exn.Message}"
                    printer.WriteException exn
                    printer.Info "Please help improve this tool by reporting this error \
                                  with any relevant data (URLs, settings, etc.) at \
                                  https://github.com/codeconscious/ccvtac/issues."
                    ExitCodes.OpError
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
        | NewSettings path ->
            newSettings printer path
        | Run settingsPath ->
            run printer settingsPath
