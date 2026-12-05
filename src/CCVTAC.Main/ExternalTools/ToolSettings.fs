namespace CCVTAC.Main.ExternalTools

open CCFSharpUtils.Text

/// Settings to govern the behavior of an external program.
type ToolSettings =
    private
        { Tool: string
          Args: string list
          WorkingDir: string }

module ToolSettings =
    open System.IO

    let tool t       = t.Tool
    let toolName t   = t.Tool |> Path.GetFileName
    let args t       = t.Args
    let argText t    = t.Args |> String.concat " "
    let workingDir t = t.WorkingDir
    let runSummary t = $"Running %s{toolName t} using `%s{tool t} %s{argText t}`."

    let create tool args workingDir : Result<ToolSettings, string> =
        if String.hasNoText tool then
            Error "Tool name must not be empty."
        else
            Ok { Tool = tool
                 Args = args
                 WorkingDir = workingDir }
