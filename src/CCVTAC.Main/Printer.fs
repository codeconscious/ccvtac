namespace CCVTAC.Main

open System
open CCFSharpUtils.Text
open Spectre.Console
open FSharpPlus

type private LogLevel =
    | Critical = 4
    | Error    = 3
    | Warning  = 2
    | Info     = 1
    | Debug    = 0

type private Colors =
    { Foreground: string option
      Background: string option
      Bold: bool }

type PrintOptions =
    { AppendLineBreak: bool
      LinesBefore: byte
      ProcessMarkup: bool }

    static member Default =
        { AppendLineBreak = true
          LinesBefore = 0uy
          ProcessMarkup = true }

    static member DefaultWithLineBefore =
        { PrintOptions.Default with LinesBefore = 1uy }

type EscapedText = EscapedText of string
type MarkedUpText = MarkedUpText of string

type Printer(showDebug: bool) =

    let colorMap: Map<LogLevel, Colors> =
        Map.ofList <|
            [ LogLevel.Critical, { Foreground = Some "white"  ; Background = Some "red3" ; Bold = true  }
              LogLevel.Error,    { Foreground = Some "red"    ; Background = None        ; Bold = false }
              LogLevel.Warning,  { Foreground = Some "yellow" ; Background = None        ; Bold = false }
              LogLevel.Info,     { Foreground = None          ; Background = None        ; Bold = false }
              LogLevel.Debug,    { Foreground = Some "grey70" ; Background = None        ; Bold = false } ]


    let mutable minimumLogLevel =
        if showDebug then LogLevel.Debug else LogLevel.Info

    let printEmptyLines (count: byte) : unit =
        for _ in 1 .. int count do
            AnsiConsole.WriteLine()

    /// Escape text so Spectre.Console markup and format strings are safe.
    let escapeText (text: string) : EscapedText =
        EscapedText <|
            text.Replace("{", "{{")
                .Replace("}", "}}")
                .Replace("[", "[[")
                .Replace("]", "]]")

    let addMarkup colors (EscapedText escapedText) : MarkedUpText =
        match colors.Foreground,
              colors.Background,
              colors.Bold
        with
        | None, None, false ->
            MarkedUpText escapedText
        | fg, bg, bold ->
            let boldPart = if bold then "bold " else String.Empty
            let fgPart = defaultArg fg "default"
            let bgPart = match bg with Some b -> $" on {b}" | None -> String.Empty
            let markUp = $"{boldPart}{fgPart}{bgPart}"
            MarkedUpText $"[{markUp}]{escapedText}[/]"

    let ask title (choices: string list) : string =
        AnsiConsole.Prompt(
            SelectionPrompt<string>()
                .Title(title)
                .AddChoices(choices))

    let print logLevel message maybePrintOptions : unit =
        if String.hasNoText message then
            raise (ArgumentException(nameof message, "Message cannot be empty."))

        if logLevel >= minimumLogLevel then
            let printOptions = maybePrintOptions |> option id PrintOptions.Default

            printEmptyLines printOptions.LinesBefore

            let escapedMessage = escapeText message

            if printOptions.ProcessMarkup then
                let (MarkedUpText markup) = addMarkup colorMap[logLevel] escapedMessage
                AnsiConsole.Markup markup
            else
                // AnsiConsole.Write uses format strings internally; escapedMessage already duplicates braces.
                let (EscapedText text) = escapedMessage
                AnsiConsole.Write text

            if printOptions.AppendLineBreak then
                AnsiConsole.WriteLine()

    /// Toggle showing or hiding debug messages.
    member this.ShowDebug(shouldEnable) =
        minimumLogLevel <- if shouldEnable then LogLevel.Debug else LogLevel.Info

    member this.PrintTable(table: Table) =
        AnsiConsole.Write table

    member this.Critical(message) =
        print LogLevel.Critical message None

    member this.Error(message) =
        print LogLevel.Error message None

    member this.Error(message, options) =
        print LogLevel.Error message (Some options)

    member this.Warning(message) =
        print LogLevel.Warning message None

    member this.Warning(message, options) =
        print LogLevel.Warning message (Some options)

    member this.Info(message) =
        print LogLevel.Info message None

    member this.Info(message, options) =
        print LogLevel.Info message (Some options)

    member this.Debug(message) =
        print LogLevel.Debug message None

    member this.EmptyLine() =
        printEmptyLines 1uy

    member this.WriteException(exn) =
        AnsiConsole.WriteException exn

    member this.GetInput(prompt) : string =
        printEmptyLines 1uy
        AnsiConsole.Ask<string>($"[skyblue1]{prompt}[/]")

    member this.AskToBool(question, yesAnswer, noAnswer) : bool =
        (ask question [ yesAnswer; noAnswer ]) = yesAnswer

    member this.AskToProceed(question) =
        let yes, no = "Proceed", "Skip"
        if (ask question [ yes; no ]) = yes
        then Proceed
        else Decline
