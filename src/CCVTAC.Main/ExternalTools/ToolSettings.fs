namespace CCVTAC.Main.ExternalTools

/// Settings to govern the behavior of an external program.
type ToolSettings =
    private
        { Tool: string
          Args: string list
          WorkingDirectory: string }

module ToolSettings =
    // Accessors
    let tool t             = t.Tool
    let args t             = t.Args
    let workingDirectory t = t.WorkingDirectory

    let create tool args workingDirectory : Result<ToolSettings, string> =
        if System.String.IsNullOrWhiteSpace tool then
            Error "Tool name must not be empty."
        else
            Ok { Tool = tool
                 Args = args
                 WorkingDirectory = workingDirectory }
