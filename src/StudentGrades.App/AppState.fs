namespace StudentGrades.App

open StudentGrades.Core
open StudentGrades.Data

/// User-facing wording for errors. Kept out of Core so Core stays UI-agnostic.
module Messages =

    let describe (e: AppError) : string =
        match e with
        | Unauthorized -> "You do not have permission to perform this action."
        | DuplicateId id -> sprintf "A student with ID '%s' already exists." id
        | NotFound what -> sprintf "'%s' was not found." what
        | InvalidId -> "Student ID cannot be empty."
        | InvalidName -> "Student name cannot be empty."
        | InvalidUsername -> "Username cannot be empty."
        | InvalidScore _ -> sprintf "Score must be a number between %g and %g." Constants.MinScore Constants.MaxScore
        | InvalidCourse -> "Course name cannot be empty."
        | DuplicateCourse c -> sprintf "This student already has a grade for '%s'." c
        | InvalidCredentials -> "Invalid username or password."
        | FieldTooLong(field, max) -> sprintf "%s cannot be longer than %d characters." field max
        | InvalidCharacters field ->
            sprintf "%s cannot contain control characters, line breaks or invisible formatting characters (such as zero-width spaces or direction marks)." field
        | InvalidNumber _ -> "Score must be a number, for example 87.5."

    let describeData (e: DataError) : string =
        match e with
        | CorruptFile(path, reason) -> sprintf "The data file '%s' is corrupt or invalid: %s" path reason
        | IoFailure(path, reason) -> sprintf "Could not read or write '%s': %s" path reason
        | UsersMissing path ->
            sprintf "The user database '%s' is missing, although other data of this installation exists. For security the default accounts were not recreated automatically." path
        | MissingWithBackup path ->
            sprintf "The data file '%s' is missing, but a backup of it ('%s.bak') exists, so it was not recreated automatically." path (System.IO.Path.GetFileName path)

/// Application state for one signed-in session. It owns the student list (the single source of
/// truth - UI controls only display it), applies Core operations as the signed-in user, and saves
/// after every successful change. If saving fails the in-memory list is left unchanged.
type AppState(repo: Repository, user: User, initial: Student list) =
    let mutable students = initial
    let mutable selected: string option = None

    let apply (op: Student list -> Result<Student list, AppError>) : Result<unit, string> =
        match op students with
        | Error e -> Error(Messages.describe e)
        | Ok updated ->
            match repo.SaveStudents updated with
            | Error de -> Error(Messages.describeData de)
            | Ok() ->
                students <- updated
                Ok()

    member _.User = user
    member _.Role = user.Role
    member _.Students: Student list = students

    /// Asks Core whether this user may do something (used to show/hide controls).
    member _.Can(permission: Permission) = Authorization.can user.Role permission

    /// Student shared between the Students and Grades screens.
    member _.SelectedStudentId
        with get () = selected
        and set (value: string option) = selected <- value

    member _.Find(id: string) = StudentOps.tryFind id students
    member _.Search(query: string) = StudentOps.search query students
    member _.Stats() = Statistics.classStats students
    member _.Ranking() = Statistics.ranking students
    member _.TopPerformer() = Statistics.topPerformer students
    member _.LowestPerformer() = Statistics.lowestPerformer students

    member _.AddStudent(id: string, name: string) : Result<unit, string> =
        apply (StudentOps.addStudent user.Role id name)

    member _.EditStudent(originalId: string, newId: string, newName: string) : Result<unit, string> =
        let r = apply (StudentOps.editStudent user.Role originalId newId newName)
        if r.IsOk && selected |> Option.exists (Keys.same originalId) then
            selected <- Some(newId.Trim())
        r

    member _.RemoveStudent(id: string) : Result<unit, string> =
        let r = apply (StudentOps.removeStudent user.Role id)
        if r.IsOk && selected |> Option.exists (Keys.same id) then
            selected <- None
        r

    member _.AddGrade(studentId: string, course: string, score: float) : Result<unit, string> =
        apply (StudentOps.addGrade user.Role studentId course score)

    member _.EditGrade(studentId: string, course: string, score: float) : Result<unit, string> =
        apply (StudentOps.editGrade user.Role studentId course score)

    member _.RemoveGrade(studentId: string, course: string) : Result<unit, string> =
        apply (StudentOps.removeGrade user.Role studentId course)
