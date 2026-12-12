namespace StudentGrades.Data

open System
open System.IO

type FileKind =
    | UsersFile
    | StudentsFile

/// A usable backup found next to a damaged data file.
type BackupOffer =
    { BackupPath: string
      LastWritten: DateTime
      RecordCount: int }

/// Restoring a damaged data file from its `.bak` copy. Nothing here runs automatically:
/// the caller must ask the user first. The damaged file is never deleted or overwritten -
/// it is copied to `<file>.corrupt-<timestamp>` before the backup is put in its place,
/// and the backup itself is left untouched. A file that is missing (but has a backup) is restored
/// the same way, with nothing to preserve.
module Recovery =

    let backupPath (path: string) : string = path + ".bak"

    /// Ok if `<path>.bak` exists AND passes the same validation as a normal load.
    let findBackup (kind: FileKind) (path: string) : Result<BackupOffer, string> =
        let bak = backupPath path
        if not (File.Exists bak) then
            Error "there is no backup (.bak) file"
        else
            let counted =
                match kind with
                | UsersFile -> JsonRepository.loadUsers bak |> Result.map List.length
                | StudentsFile -> JsonRepository.loadStudents bak |> Result.map List.length
            match counted with
            | Ok n ->
                Ok
                    { BackupPath = bak
                      LastWritten = File.GetLastWriteTime bak
                      RecordCount = n }
            | Error(CorruptFile(_, reason)) -> Error(sprintf "the backup is damaged too (%s)" reason)
            | Error(IoFailure(_, reason)) -> Error(sprintf "the backup cannot be read (%s)" reason)
            | Error _ -> Error "the backup cannot be read"

    let private preservedName (path: string) : string =
        let stamp = DateTime.Now.ToString "yyyyMMdd-HHmmss"
        let rec pick i =
            let candidate =
                if i = 0 then sprintf "%s.corrupt-%s" path stamp else sprintf "%s.corrupt-%s-%d" path stamp i
            if File.Exists candidate then pick (i + 1) else candidate
        pick 0

    /// Puts the backup in place of the damaged (or missing) file. Returns the path where the damaged
    /// file was kept, or None when the file was missing so there was nothing to keep.
    /// Fails (changing nothing) if there is no valid backup.
    let restoreFromBackup (kind: FileKind) (path: string) : Result<string option, DataError> =
        match findBackup kind path with
        | Error why -> Error(CorruptFile(path, "cannot restore: " + why))
        | Ok offer ->
            JsonRepository.ioGuard path (fun () ->
                let preserved =
                    if File.Exists path then
                        let copy = preservedName path
                        File.Copy(path, copy, false) // never overwrites an earlier preserved copy
                        Some copy
                    else
                        None
                let tmp = path + ".restore.tmp"
                try
                    File.Copy(offer.BackupPath, tmp, true)
                    File.Move(tmp, path, true)
                    Ok preserved
                with _ ->
                    (try File.Delete tmp with _ -> ())
                    reraise ())
