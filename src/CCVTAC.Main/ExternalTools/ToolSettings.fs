namespace CCVTAC.Main.ExternalTools

open CCFSharpUtils.Text
open System.IO

/// A type representing the context of the tool's execution.
type Context =
    /// Running as its own task.
    | MainTask
    /// Running as a child of a parent task.
    | SubTask

/// Settings to govern the behavior of an external program.
type ToolSettings =
    private
        {
            /// The name or path of the external program. Use the same text
            /// that you would enter on your command line to invoke it.
            Tool: string

            /// Arguments to be provided to the tool.
            Args: string list

            /// The temporary directory that the tool should work in.
            WorkingDir: string

            /// The context of the tool's execution.
            Context: Context
        }

module ToolSettings =

    let tool       t = t.Tool
    let toolName   t = t.Tool |> Path.GetFileName
    let args       t = t.Args
    let argText    t = t.Args |> String.concat " "
    let workingDir t = t.WorkingDir
    let runSummary t =
        let body = $"Running {toolName t} using `{tool t} {argText t}`."
        match t.Context with
        | MainTask -> String.nl + body
        | SubTask  -> body

    let create tool args workingDir context : Result<ToolSettings, string> =
        if String.hasNoText tool then
            Error "Tool name must not be empty."
        else
            Ok { Tool = tool
                 Args = args
                 WorkingDir = workingDir
                 Context = context }
