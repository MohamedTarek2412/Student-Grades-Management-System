namespace StudentGrades.Data

open System
open System.IO
open System.Text
open System.Text.Json
open StudentGrades.Core
open StudentGrades.Data.Dtos

type DataError =
    /// The file exists but is not valid JSON or breaks the data rules. It is never overwritten.
    | CorruptFile of path: string * reason: string
    /// The file could not be read or written (permissions, disk, locked file...).
    | IoFailure of path: string * reason: string
    /// The file does not exist but its backup (<file>.bak) does. It is NOT recreated from seed data
    /// (the next save would overwrite that backup); the user is offered the backup instead.
    | MissingWithBackup of path: string
    /// users.json is missing (and has no backup) although the rest of an existing installation is
    /// there. The default accounts are NOT recreated automatically: that would silently hand out
    /// known demo credentials on a machine that holds real data.
    | UsersMissing of path: string

/// Persistence functions, so tests and the GUI can use the same API.
type Repository =
    { LoadUsers: unit -> Result<User list, DataError>
      SaveUsers: User list -> Result<unit, DataError>
      LoadStudents: unit -> Result<Student list, DataError>
      SaveStudents: Student list -> Result<unit, DataError> }

/// Two separate files: users.json (authentication data) and students.json (academic data).
module JsonRepository =

    let private options = JsonSerializerOptions(WriteIndented = true)

    let usersPath (directory: string) = Path.Combine(directory, "users.json")
    let studentsPath (directory: string) = Path.Combine(directory, "students.json")

    /// Default location: %AppData%\StudentGrades
    let defaultDirectory () =
        Path.Combine(Environment.GetFolderPath Environment.SpecialFolder.ApplicationData, "StudentGrades")

    let internal ioGuard (path: string) (f: unit -> Result<'a, DataError>) : Result<'a, DataError> =
        try
            f ()
        with
        | :? IOException
        | :? UnauthorizedAccessException as e -> Error(IoFailure(path, e.Message))

    /// Write to a temp file first (flushed to disk), then swap it in. The previous version is kept
    /// as <file>.bak, so a crash or full disk mid-write cannot destroy existing data. A failed
    /// write removes its temp file and leaves the existing file untouched.
    let private writeSafely (path: string) (text: string) : Result<unit, DataError> =
        ioGuard path (fun () ->
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath path)) |> ignore
            let tmp = path + ".tmp"
            try
                let bytes = UTF8Encoding(false).GetBytes text
                (use stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
                 stream.Write(bytes, 0, bytes.Length)
                 stream.Flush true)
                if File.Exists path then
                    File.Replace(tmp, path, path + ".bak")
                else
                    File.Move(tmp, path)
                Ok()
            with _ ->
                (try File.Delete tmp with _ -> ())
                reraise ())

    /// Ok None = file does not exist.
    let private readIfExists (path: string) : Result<string option, DataError> =
        ioGuard path (fun () ->
            if Directory.Exists path then
                Error(IoFailure(path, "Expected a file, but found a directory."))
            elif File.Exists path then
                Ok(Some(File.ReadAllText path))
            else
                Ok None)

    /// Reads and converts a data file. Anything wrong with the CONTENT - bad JSON, wrong shape,
    /// rule violations, or a shape the converters did not anticipate - is reported as `CorruptFile`
    /// (so the recovery flow is offered); a damaged file must never crash the application.
    let private parse<'file, 'a> (path: string) (convert: 'file -> Result<'a list, string>) (text: string) : Result<'a list, DataError> =
        try
            let file = JsonSerializer.Deserialize<'file>(text, options)
            if isNull (box file) then
                Error(CorruptFile(path, "File is empty or 'null'"))
            else
                try
                    convert file |> Result.mapError (fun reason -> CorruptFile(path, reason))
                with e when not (e :? OutOfMemoryException) ->
                    Error(CorruptFile(path, sprintf "The content could not be interpreted (%s)" e.Message))
        with
        | :? JsonException as e -> Error(CorruptFile(path, e.Message))
        | :? NotSupportedException as e -> Error(CorruptFile(path, e.Message))

    let private load<'file, 'a> (path: string) (convert: 'file -> Result<'a list, string>) : Result<'a list option, DataError> =
        match readIfExists path with
        | Error e -> Error e
        | Ok None -> Ok None
        | Ok(Some text) -> parse<'file, 'a> path convert text |> Result.map Some

    /// A missing file means "no data yet" and loads as an empty list.
    let loadStudents (path: string) : Result<Student list, DataError> =
        load<StudentFile, Student> path toStudents |> Result.map (Option.defaultValue [])

    let saveStudents (path: string) (students: Student list) : Result<unit, DataError> =
        let file = { Students = students |> List.map ofStudent |> Array.ofList }
        writeSafely path (JsonSerializer.Serialize(file, options))

    let loadUsers (path: string) : Result<User list, DataError> =
        load<UserFile, User> path toUsers |> Result.map (Option.defaultValue [])

    let saveUsers (path: string) (users: User list) : Result<unit, DataError> =
        let file = { Users = users |> List.map ofUser |> Array.ofList }
        writeSafely path (JsonSerializer.Serialize(file, options))

    let create (directory: string) : Repository =
        { LoadUsers = fun () -> loadUsers (usersPath directory)
          SaveUsers = saveUsers (usersPath directory)
          LoadStudents = fun () -> loadStudents (studentsPath directory)
          SaveStudents = saveStudents (studentsPath directory) }

    /// First-run setup. Each file that does not exist is created from seed data; existing files
    /// (even ones holding an empty list) are left alone. A corrupt file is reported, never replaced.
    /// A missing file whose `.bak` exists is NOT re-seeded (that would later overwrite the backup):
    /// it is reported as `MissingWithBackup` before anything is created.
    /// A missing users.json with no backup is only created when the data folder is genuinely NEW
    /// (no sign of an earlier installation); otherwise it is reported as `UsersMissing`.
    let loadOrSeed (directory: string) : Result<User list * Student list, DataError> =
        let seedIfMissing path (save: string -> 'a list -> Result<unit, DataError>) (seed: unit -> 'a list) =
            if File.Exists path then Ok() else save path (seed ())

        let checkFolder () =
            ioGuard directory (fun () ->
                if File.Exists directory then
                    Error(IoFailure(directory, "The data folder path is a file, not a directory."))
                else
                    let usersFile = usersPath directory
                    let studentsFile = studentsPath directory
                    match [ usersFile; studentsFile ] |> List.tryFind Directory.Exists with
                    | Some path -> Error(IoFailure(path, "Expected a file, but found a directory."))
                    | None ->
                        let blocked =
                            [ usersFile; studentsFile ]
                            |> List.tryFind (fun p -> not (File.Exists p) && File.Exists(p + ".bak"))

                        // Evidence of an earlier installation: the student data (or its backup) or a preserved
                        // damaged copy of either file. (A leftover .tmp or the app.lock file is NOT evidence: the
                        // lock exists before the first load, and a crashed very first save leaves only a .tmp.)
                        let existingInstallation () =
                            let exists name = File.Exists(Path.Combine(directory, name))
                            let hasCopies pattern =
                                Directory.Exists directory
                                && not (Seq.isEmpty (Directory.EnumerateFiles(directory, pattern)))
                            exists "students.json"
                            || exists "students.json.bak"
                            || hasCopies "users.json.corrupt-*"
                            || hasCopies "students.json.corrupt-*"

                        let usersMissing = not (File.Exists usersFile)

                        match blocked with
                        | Some path -> Error(MissingWithBackup path)
                        | None when usersMissing && existingInstallation () -> Error(UsersMissing usersFile)
                        | None -> Ok())

        match checkFolder () with
        | Error e -> Error e
        | Ok() ->
            let seedUsers = seedIfMissing (usersPath directory) saveUsers Seed.defaultUsers
            let seedStudents = seedIfMissing (studentsPath directory) saveStudents Seed.sampleStudents
            match seedUsers, seedStudents with
            | Error e, _
            | _, Error e -> Error e
            | Ok(), Ok() ->
                match loadUsers (usersPath directory), loadStudents (studentsPath directory) with
                | Ok users, Ok students -> Ok(users, students)
                | Error e, _
                | _, Error e -> Error e
