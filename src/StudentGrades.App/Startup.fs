namespace StudentGrades.App

open System.IO
open StudentGrades.Core
open StudentGrades.Data

type StartupOutcome =
    | Ready of User list * Student list
    | Failed of string

/// Loads the data files at startup. A damaged or missing-but-backed-up file is NEVER replaced
/// automatically: if a valid backup exists the user is asked (via `confirmRestore`) whether to
/// restore it, and a damaged file is kept as `<name>.corrupt-<timestamp>`. UI-free so it can be
/// unit tested.
module Startup =

    // at most one restore per data file, plus one attempt to load the result
    let private maxRestores = 2

    let loadData (directory: string) (confirmRestore: string -> bool) (notify: string -> unit) : StartupOutcome =
        let kindOf (path: string) =
            if Path.GetFullPath path = Path.GetFullPath(JsonRepository.usersPath directory) then
                UsersFile
            else
                StudentsFile

        let rec attempt (restores: int) =
            match JsonRepository.loadOrSeed directory with
            | Ok(users, students) -> Ready(users, students)
            | Error((CorruptFile(path, _) | MissingWithBackup path) as problem) ->
                let missing =
                    match problem with
                    | MissingWithBackup _ -> true
                    | _ -> false
                let what = Messages.describeData problem
                let name = Path.GetFileName path
                match Recovery.findBackup (kindOf path) path with
                | Error why ->
                    let advice =
                        if missing then
                            sprintf "Your files were not changed. Repair or move the backup '%s.bak' (keep a copy), then start the application again. To start with new demo data, delete the backup as well." name
                        else
                            "Your files were not changed. Fix or delete the damaged file (keep a copy), then start the application again."
                    Failed(sprintf "%s\n\nNo backup can be used: %s.\n%s" what why advice)
                | Ok _ when restores >= maxRestores -> Failed what
                | Ok offer ->
                    let when' = offer.LastWritten.ToString "yyyy-MM-dd HH:mm"
                    let prompt =
                        if missing then
                            sprintf "%s\n\nThe backup is from %s and holds %d record(s).\n\nRestore it as '%s'? Nothing is deleted or overwritten. Changes made after the backup was taken will be missing."
                                what when' offer.RecordCount name
                        else
                            sprintf "%s\n\nA backup from %s with %d record(s) is available.\n\nRestore it? The damaged file will be kept next to it as '%s.corrupt-<date>'. Any changes made after the backup was taken will be lost."
                                what when' offer.RecordCount name
                    if not (confirmRestore prompt) then
                        Failed(what + "\n\nNothing was changed.")
                    else
                        match Recovery.restoreFromBackup (kindOf path) path with
                        | Ok(Some preserved) ->
                            notify (sprintf "The backup was restored.\nThe damaged file was kept as:\n%s" preserved)
                            attempt (restores + 1)
                        | Ok None ->
                            notify (sprintf "The backup was restored as '%s'." name)
                            attempt (restores + 1)
                        | Error e -> Failed(Messages.describeData e)
            | Error(UsersMissing path as problem) ->
                // Never recreate the user database on its own (it would reinstate known demo
                // passwords). No file is created or changed.
                Failed(
                    sprintf "%s

Your files were not changed.

Restore '%s' from a copy (for example from a backup of the data folder). To start completely fresh, close the application and move or delete the whole data folder - note that this also removes the student data." (Messages.describeData problem) (Path.GetFileName path)
                )
            | Error e -> Failed(Messages.describeData e)

        attempt 0

    /// After a successful sign-in, an account that still uses an older (weaker) password hash is
    /// re-hashed with the current settings and saved. Returns the (possibly updated) user list.
    /// If saving fails the list is returned unchanged - the sign-in itself already succeeded.
    let upgradeAfterLogin (repo: Repository) (users: User list) (user: User) (password: string) : User list =
        if not (Auth.needsUpgrade user) then
            users
        else
            let upgraded = Auth.upgradeHash user password
            let updated = users |> List.map (fun u -> if Keys.same u.Username user.Username then upgraded else u)
            match repo.SaveUsers updated with
            | Ok() -> updated
            | Error _ -> users
