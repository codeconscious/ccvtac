namespace CCVTAC.Main.ExternalTools

open CCFSharpUtils.Text
open System.IO

/// Settings to govern the behavior of an external program.
type ToolSettings =
    private
        {
            /// The name or path of the external program. Use the same
            /// text that you would enter on your command line.
            Tool: string

            /// Arguments to be provided to the tool.
            Args: string list

            /// The temporary directory that the tool should work in.
            WorkingDir: string
        }

module ToolSettings =

    let tool       t = t.Tool
    let toolName   t = t.Tool |> Path.GetFileName
    let args       t = t.Args
    let argText    t = t.Args |> String.concat " "
    let workingDir t = t.WorkingDir
    let runSummary t = $"Running {toolName t} using `{tool t} {argText t}`."

    let create tool args workingDir : Result<ToolSettings, string> =
        if String.hasNoText tool then
            Error "Tool name must not be empty."
        else
            Ok { Tool = tool
                 Args = args
                 WorkingDir = workingDir }
