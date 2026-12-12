module PrinterTests

open CCVTAC.Main
open Spectre.Console
open Spectre.Console.Testing
open System
open Xunit

module PrinterOutputTests =

    let private render (showDebug: bool) (action: Printer -> unit) : string =
        let original = AnsiConsole.Console
        let console = new TestConsole()
        AnsiConsole.Console <- console
        try
            action (Printer showDebug)
            console.Output
        finally
            AnsiConsole.Console <- original

    [<Fact>]
    let ``Info message keeps square brackets literal`` () =
        let output = render false _.Info("[red]literal[/]")

        Assert.Contains("[red]literal[/]", output)

    [<Fact>]
    let ``Info message keeps curly braces unchanged`` () =
        let output = render false _.Info("config {x}")

        Assert.Contains("config {x}", output)
        Assert.DoesNotContain("{{x}}", output)

    [<Fact>]
    let ``Unprocessed message is written as raw text`` () =
        let options = { PrintOptions.Default with ProcessMarkup = false }
        let output = render false _.Info("[red]raw[/]", options)

        Assert.Contains("[red]raw[/]", output)

    [<Fact>]
    let ``Empty message raises ArgumentException`` () =
        Assert.Throws<ArgumentException>(fun () ->
            render false _.Info("") |> ignore)
        |> ignore

    [<Fact>]
    let ``Debug message is suppressed when debug is disabled`` () =
        let output = render false _.Debug("hidden")

        Assert.Equal(String.Empty, output)

    [<Fact>]
    let ``Debug message is written after enabling debug`` () =
        let output =
            render false (fun p ->
                p.ShowDebug(true)
                p.Debug("shown"))

        Assert.Contains("shown", output)

    [<Fact>]
    let ``Line break is omitted when AppendLineBreak is false`` () =
        let options = { PrintOptions.Default with AppendLineBreak = false }
        let output = render false _.Info("x", options)

        Assert.Equal("x", output)

module PrinterColorTests =

    let private renderAnsi (action: unit -> unit) : string =
        let original = AnsiConsole.Console
        let console = (new TestConsole()).EmitAnsiSequences()
        AnsiConsole.Console <- console
        try
            action ()
            console.Output
        finally
            AnsiConsole.Console <- original

    let private expectedStyled (style: Style) (text: string) : string =
        renderAnsi (fun () -> AnsiConsole.Write(Spectre.Console.Text(text, style)))

    let private printed (showDebug: bool) (action: Printer -> unit) : string =
        renderAnsi (fun () -> action (Printer showDebug))

    let private noLineBreak = { PrintOptions.Default with AppendLineBreak = false }

    [<Fact>]
    let ``Critical messages are white bold text on red3`` () =
        let style = Style(Color.White, Color.Red3, Decoration.Bold)

        let output = printed false _.Critical("x", noLineBreak)

        Assert.Equal(expectedStyled style "x", output)

    [<Fact>]
    let ``Error messages are red text`` () =
        let style = Style(Color.Red)

        let output = printed false _.Error("x", noLineBreak)

        Assert.Equal(expectedStyled style "x", output)

    [<Fact>]
    let ``Warning messages are yellow text`` () =
        let style = Style(Color.Yellow)

        let output = printed false _.Warning("x", noLineBreak)

        Assert.Equal(expectedStyled style "x", output)

    [<Fact>]
    let ``Debug messages are grey70 text`` () =
        let style = Style(Color.Grey70)

        let output = printed true _.Debug("x")

        Assert.Equal(expectedStyled style "x" + "\n", output)

    [<Fact>]
    let ``Info messages have no styling applied`` () =
        let output = printed false _.Info("x", noLineBreak)

        Assert.Equal(expectedStyled Style.Plain "x", output)
        Assert.DoesNotContain("\u001b[", output)

    [<Fact>]
    let ``Styled messages keep square brackets literal`` () =
        let style = Style(Color.Red)

        let output = printed false _.Error("[x]", noLineBreak)

        Assert.Equal(expectedStyled style "[x]", output)
