namespace CCVTAC.Main.PostProcessing

open CCFSharpUtils
open CCFSharpUtils.Text
open System

module MetadataUtilities =

    let private uploaderSummary (v: VideoMetadata) : string =
        let suffix =
            match List.tryFind String.hasText [v.UploaderUrl; v.UploaderId] with
            | Some x -> $" ({x})"
            | None -> String.Empty
        v.Uploader + suffix

    let private formattedUploadDate (dateText: string) : string =
        let y = dateText[0..3]
        let m = dateText[4..5]
        let d = dateText[6..7]
        sprintf "%s/%s/%s" m d y

    let generateComment (v: VideoMetadata) (c: CollectionMetadata option) : string =
        let sb = SB()
        sb.AppendLine "CCVTAC SOURCE DATA:" |> ignore
        sb.AppendLine $"■ Downloaded: %O{DateTime.Now}" |> ignore
        sb.AppendLine $"■ URL: {v.WebpageUrl}" |> ignore
        sb.AppendLine $"■ Title: {v.Fulltitle}" |> ignore
        sb.AppendLine $"■ Uploader: {uploaderSummary v}" |> ignore

        if String.hasText v.Creator && v.Creator <> v.Uploader then
            sb.AppendLine $"■ Creator: {v.Creator}" |> ignore

        if String.hasText v.Artist then
            sb.AppendLine $"■ Artist: {v.Artist}" |> ignore

        if String.hasText v.Album then
            sb.AppendLine $"■ Album: {v.Album}" |> ignore

        if String.hasText v.Title && v.Title <> v.Fulltitle then
            sb.AppendLine $"■ Track Title: {v.Title}" |> ignore

        if v.UploadDate.Length = 8 then
            sb.AppendLine $"■ Uploaded: {formattedUploadDate v.UploadDate}" |> ignore

        let description = String.textElse "None." v.Description
        sb.AppendLine $"■ Video description: {description}" |> ignore

        match c with
        | Some c' ->
            sb.AppendLine() |> ignore
            sb.AppendLine $"■ Playlist name: {c'.Title}" |> ignore
            sb.AppendLine $"■ Playlist URL: {c'.WebpageUrl}" |> ignore
            match v.PlaylistIndex with
                | Some index -> if index > 0u then sb.AppendLine $"■ Playlist index: %d{index}" |> ignore
                | None -> ()
            if String.hasText c'.Description then
                sb.AppendLine($"■ Playlist description: {c'.Description}") |> ignore
        | None -> ()

        sb.ToString()
