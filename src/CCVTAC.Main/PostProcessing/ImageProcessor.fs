namespace CCVTAC.Main.PostProcessing

open CCVTAC.Main
open CCVTAC.Main.ExternalTools
open System.IO

module ImageProcessor =

    let private programName = "mogrify"

    let run (printer: Printer) workDir : unit =
        if not (Directory.Exists workDir) then
            printer.Error $"Working directory does not exist: {workDir}"
        else
            let jpgFiles =
                Directory.GetFiles(workDir, "*.jpg")
                |> Array.map Path.GetFileName
                |> List.ofArray

#nowarn FS3261 // For IDEs only, which emit a null warning in createValidated, though compilation itself is fine.
            if List.isEmpty jpgFiles then
                printer.Error $"No JPG files found in {workDir}."
            else
                let args = [ "-trim"; "-fuzz"; "10%" ] @ jpgFiles

                match ToolSettings.create programName args workDir SubTask with
                | Ok settings -> Runner.runTool printer settings |> ignore
                | Error msg   -> printer.Error msg
#warnon FS3261
