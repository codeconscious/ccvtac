namespace CCVTAC.Main

open System
open CCFSharpUtils.Collections
open CCFSharpUtils.Text
open Spectre.Console
open FSharpPlus

type private LogLevel =
    | Critical = 4
    | Error    = 3
    | Warning  = 2
    | Info     = 1
    | Debug    = 0

type private Style =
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

/// Text that has been escaped for Spectre.Console markup, so square
/// brackets in the original message are displayed literally.
type EscapedText = EscapedText of string

/// Text containing Spectre.Console markup tags (for example, color and
/// decoration), ready to be passed to AnsiConsole.Markup.
type MarkedUpText = MarkedUpText of string

type Printer(showDebug: bool) =
    let defaultStyle = { Foreground = None; Background = None; Bold = false }

    let styleMap: Map<LogLevel, Style> =
        Map.ofList <|
            [ LogLevel.Critical, { Foreground = Some "white"; Background = Some "red3"; Bold = true  }
              LogLevel.Error,    { defaultStyle with Foreground = Some "red" }
              LogLevel.Warning,  { defaultStyle with Foreground = Some "yellow" }
              LogLevel.Info,       defaultStyle
              LogLevel.Debug,    { defaultStyle with Foreground = Some "grey70" } ]

    let mutable minimumLogLevel =
        if showDebug then LogLevel.Debug else LogLevel.Info

    let printEmptyLines (count: byte) : unit =
        for _ in 1 .. int count do
            AnsiConsole.WriteLine()

    let escapeText text : EscapedText =
        EscapedText <| Markup.Escape text

    let markUpText style (EscapedText escapedText) : MarkedUpText =
        match style.Foreground, style.Background, style.Bold with
        | None, None, false ->
            MarkedUpText escapedText
        | fg, bg, bold ->
            let boldPart = if bold then "bold " else String.Empty
            let fgPart = defaultArg fg "default"
            let bgPart = match bg with Some b -> $" on {b}" | None -> String.Empty
            let markUp = $"{boldPart}{fgPart}{bgPart}"
            MarkedUpText $"[{markUp}]{escapedText}[/]"

    let processText style = escapeText >> markUpText style

    let print logLevel maybePrintOptions text : unit =
        if String.hasNoText text then
            raise (ArgumentException(nameof text, "Message cannot be empty."))

        if logLevel >= minimumLogLevel then
            let printOptions = maybePrintOptions |> option id PrintOptions.Default
            printEmptyLines printOptions.LinesBefore

            if printOptions.ProcessMarkup then
                let (MarkedUpText markedUpText) =
                    let style = styleMap |> Map.tryFindElse logLevel defaultStyle
                    processText style text
                AnsiConsole.Markup markedUpText
            else
                AnsiConsole.Write(Spectre.Console.Text(text))

            if printOptions.AppendLineBreak then
                AnsiConsole.WriteLine()

    let ask title (choices: string list) : string =
        AnsiConsole.Prompt(
            SelectionPrompt<string>()
                .Title(Markup.Escape title)
                .AddChoices(choices |> List.map Markup.Escape))

    /// Toggle showing or hiding debug messages.
    member this.ShowDebug(shouldEnable) =
        minimumLogLevel <- if shouldEnable then LogLevel.Debug else LogLevel.Info

    member this.PrintTable(table: Table) =
        AnsiConsole.Write table

    member this.Critical(message) =
        print LogLevel.Critical None message

    member this.Critical(message, options) =
        print LogLevel.Critical (Some options) message

    member this.Error(message) =
        print LogLevel.Error None message

    member this.Error(message, options) =
        print LogLevel.Error (Some options) message

    member this.Warning(message) =
        print LogLevel.Warning None message

    member this.Warning(message, options) =
        print LogLevel.Warning (Some options) message

    member this.Info(message) =
        print LogLevel.Info None message

    member this.Info(message, options) =
        print LogLevel.Info (Some options) message

    member this.Debug(message) =
        print LogLevel.Debug None message

    member this.EmptyLine() =
        printEmptyLines 1uy

    member this.WriteException(exn) =
        AnsiConsole.WriteException exn

    member this.GetInput(prompt: string) : string =
        printEmptyLines 1uy
        AnsiConsole.Ask<string>($"[skyblue1]{Markup.Escape prompt}[/]")

    member this.AskToBool(question, yesAnswer, noAnswer) : bool =
        (ask question [ yesAnswer; noAnswer ]) = yesAnswer

    member this.AskToProceed(question) : ConfirmationChoice =
        let yes, no = "Proceed", "Skip"
        if (ask question [ yes; no ]) = yes
        then Proceed
        else Decline
