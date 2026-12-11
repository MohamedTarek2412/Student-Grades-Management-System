module AppStateTests

open System.IO
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open StudentGrades.App
open TestHelpers
open RepositoryTests

let private admin = Auth.createUser "admin" "pw" Admin
let private viewer = Auth.createUser "viewer" "pw" Viewer
let private start = [ student "S1" "Ann" [ "Math", 80.0 ]; student "S2" "Bob" [] ]

/// In-memory repository that records every save (and can be told to fail).
let private memoryRepo (fail: bool) =
    let saved = ResizeArray<Student list>()
    let repo =
        { LoadUsers = fun () -> Ok []
          SaveUsers = fun _ -> Ok()
          LoadStudents = fun () -> Ok []
          SaveStudents =
            fun s ->
                if fail then
                    Error(IoFailure("students.json", "disk full"))
                else
                    saved.Add s
                    Ok() }
    repo, saved

let private isError r =
    match r with
    | Error(_: string) -> true
    | Ok() -> false

[<Fact>]
let ``admin changes update the state and are saved`` () =
    let repo, saved = memoryRepo false
    let state = AppState(repo, admin, start)
    Assert.True((state.AddStudent("S3", "Cy")).IsOk)
    Assert.True((state.AddGrade("S3", "Art", 70.0)).IsOk)
    Assert.True((state.EditGrade("S3", "Art", 75.0)).IsOk)
    Assert.Equal(3, state.Students.Length)
    Assert.Equal(3, saved.Count)
    Assert.Equal<Student list>(state.Students, saved.[saved.Count - 1])
    Assert.True((state.RemoveGrade("S3", "Art")).IsOk)
    Assert.True((state.RemoveStudent "S3").IsOk)
    Assert.Equal(2, state.Students.Length)

[<Fact>]
let ``viewer cannot change anything and nothing is saved`` () =
    let repo, saved = memoryRepo false
    let state = AppState(repo, viewer, start)
    let results =
        [ state.AddStudent("S3", "Cy")
          state.EditStudent("S1", "S1", "X")
          state.RemoveStudent "S1"
          state.AddGrade("S1", "Art", 50.0)
          state.EditGrade("S1", "Math", 50.0)
          state.RemoveGrade("S1", "Math") ]
    Assert.All(results, fun r -> Assert.Equal(Error "You do not have permission to perform this action.", r))
    Assert.Empty saved
    Assert.Equal<Student list>(start, state.Students)

[<Fact>]
let ``viewer can read statistics search and rankings`` () =
    let repo, _ = memoryRepo false
    let state = AppState(repo, viewer, start)
    Assert.True(state.Can ViewStudents && state.Can ViewReports)
    Assert.False(state.Can ManageStudents || state.Can ManageGrades)
    Assert.Equal(2, state.Stats().StudentCount)
    Assert.Equal(1, (state.Search "ann").Length)
    Assert.Equal(2, state.Ranking().Length)
    Assert.Equal("S1", (state.TopPerformer() |> Option.get |> fst).Id)

[<Fact>]
let ``a failed save reports the error and leaves the state unchanged`` () =
    let repo, _ = memoryRepo true
    let state = AppState(repo, admin, start)
    match state.AddStudent("S3", "Cy") with
    | Error m -> Assert.Contains("disk full", m)
    | Ok() -> failwith "expected an error"
    Assert.Equal<Student list>(start, state.Students)

[<Fact>]
let ``failed saves leave state unchanged for all six mutations`` () =
    let mutations =
        [ "AddStudent", fun (state: AppState) -> state.AddStudent("S3", "Cy")
          "EditStudent", fun state -> state.EditStudent("S1", "S10", "Ann")
          "RemoveStudent", fun state -> state.RemoveStudent "S1"
          "AddGrade", fun state -> state.AddGrade("S2", "Art", 70.0)
          "EditGrade", fun state -> state.EditGrade("S1", "Math", 90.0)
          "RemoveGrade", fun state -> state.RemoveGrade("S1", "Math") ]
    for name, mutate in mutations do
        let repo, saved = memoryRepo true
        let state = AppState(repo, admin, start)
        match mutate state with
        | Error message -> Assert.Contains("disk full", message)
        | Ok() -> failwithf "%s should fail when saving fails" name
        Assert.Equal<Student list>(start, state.Students)
        Assert.Empty saved

[<Fact>]
let ``validation errors become readable messages`` () =
    let repo, saved = memoryRepo false
    let state = AppState(repo, admin, start)
    Assert.Equal(Error "A student with ID 'S1' already exists.", state.AddStudent("S1", "Dup"))
    Assert.Equal(Error "Student name cannot be empty.", state.AddStudent("S9", " "))
    Assert.Equal(Error "Score must be a number between 0 and 100.", state.AddGrade("S1", "Art", 101.0))
    Assert.Equal(Error "This student already has a grade for 'Math'.", state.AddGrade("S1", "Math", 50.0))
    Assert.Equal(Error "'S9' was not found.", state.RemoveStudent "S9")
    Assert.Empty saved

[<Fact>]
let ``selection follows an edited student and clears on delete`` () =
    let repo, _ = memoryRepo false
    let state = AppState(repo, admin, start)
    state.SelectedStudentId <- Some "S1"
    state.EditStudent("S1", " S10 ", "Ann") |> ok
    Assert.Equal(Some "S10", state.SelectedStudentId)
    state.RemoveStudent "S10" |> ok
    Assert.Equal(None, state.SelectedStudentId)

[<Fact>]
let ``every error has a non-empty message`` () =
    let errors =
        [ Unauthorized; DuplicateId "x"; NotFound "x"; InvalidId; InvalidName; InvalidScore 1.0
          InvalidCourse; DuplicateCourse "x"; InvalidCredentials; InvalidUsername
          FieldTooLong("x", 1); InvalidCharacters "x"; InvalidNumber "x" ]
    for e in errors do
        Assert.False(System.String.IsNullOrWhiteSpace(Messages.describe e))
    Assert.Contains("corrupt", Messages.describeData (CorruptFile("f", "bad")))
    Assert.Contains("missing", Messages.describeData (MissingWithBackup "students.json"))
    Assert.Contains("invisible", Messages.describe (InvalidCharacters "Student ID"))

// ---- end to end with real files ----

[<Fact>]
let ``admin session persists to disk and survives a restart`` () =
    withTempDir (fun dir ->
        let users, students = JsonRepository.loadOrSeed dir |> ok
        let repo = JsonRepository.create dir
        let adminUser = Auth.login users Seed.AdminUsername Seed.AdminPassword |> ok
        let state = AppState(repo, adminUser, students)
        state.AddStudent("S2000", "Zed Example") |> ok
        state.AddGrade("S2000", "Chemistry", 91.5) |> ok
        state.EditStudent("S1001", "S1001", "Amina K. Khalil") |> ok
        state.RemoveStudent "S1008" |> ok

        // "restart": load everything again from the same folder
        let _, reloaded = JsonRepository.loadOrSeed dir |> ok
        Assert.Equal<Student list>(state.Students, reloaded)
        Assert.Equal("Amina K. Khalil", (StudentOps.tryFind "S1001" reloaded |> Option.get).Name)
        Assert.True((StudentOps.tryFind "S1008" reloaded).IsNone)
        Assert.Equal(91.5, (StudentOps.tryFind "S2000" reloaded |> Option.get).Grades.[0].Score))

[<Fact>]
let ``viewer session cannot modify files on disk`` () =
    withTempDir (fun dir ->
        let users, students = JsonRepository.loadOrSeed dir |> ok
        let before = File.ReadAllText(JsonRepository.studentsPath dir)
        let viewerUser = Auth.login users Seed.ViewerUsername Seed.ViewerPassword |> ok
        let state = AppState(JsonRepository.create dir, viewerUser, students)
        Assert.True(isError (state.AddStudent("S2000", "Zed")))
        Assert.True(isError (state.RemoveStudent "S1001"))
        Assert.True(isError (state.EditGrade("S1001", "Mathematics", 1.0)))
        Assert.Equal(before, File.ReadAllText(JsonRepository.studentsPath dir)))

[<Fact>]
let ``login rejects bad credentials with a friendly message`` () =
    let users = Seed.defaultUsers ()
    match Auth.login users "admin" "wrong" with
    | Error e -> Assert.Equal("Invalid username or password.", Messages.describe e)
    | Ok _ -> failwith "should not log in"
