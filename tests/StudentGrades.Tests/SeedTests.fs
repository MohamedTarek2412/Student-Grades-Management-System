module SeedTests

open System.IO
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open TestHelpers
open RepositoryTests

[<Fact>]
let ``first run creates both files with demo accounts and sample students`` () =
    withTempDir (fun dir ->
        let users, students = JsonRepository.loadOrSeed dir |> ok
        Assert.True(File.Exists(JsonRepository.usersPath dir))
        Assert.True(File.Exists(JsonRepository.studentsPath dir))
        Assert.Equal(2, users.Length)
        Assert.True(students.Length >= 5))

[<Fact>]
let ``demo admin and viewer can log in with their roles`` () =
    let users = Seed.defaultUsers ()
    Assert.Equal(Admin, (Auth.login users Seed.AdminUsername Seed.AdminPassword |> ok).Role)
    Assert.Equal(Viewer, (Auth.login users Seed.ViewerUsername Seed.ViewerPassword |> ok).Role)

[<Fact>]
let ``seeded users file never contains plain-text passwords`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let text = File.ReadAllText(JsonRepository.usersPath dir)
        Assert.DoesNotContain(Seed.AdminPassword, text)
        Assert.DoesNotContain(Seed.ViewerPassword, text)
        let _, _ = JsonRepository.loadOrSeed dir |> ok
        let loaded = (JsonRepository.create dir).LoadUsers() |> ok
        Assert.True((Auth.login loaded Seed.AdminUsername Seed.AdminPassword).IsOk))

[<Fact>]
let ``sample students are valid with multiple courses and varied results`` () =
    let students = Seed.sampleStudents ()
    Assert.Equal(students.Length, (students |> List.map (fun s -> s.Id) |> List.distinct).Length)
    for s in students do
        Assert.True((Validation.validateId s.Id).IsOk && (Validation.validateName s.Name).IsOk)
        for g in s.Grades do
            Assert.True((Validation.validateScore g.Score).IsOk)
    let graded = students |> List.filter (fun s -> not s.Grades.IsEmpty)
    Assert.True(graded |> List.forall (fun s -> s.Grades.Length >= 3))
    let stats = Statistics.classStats students
    Assert.True(stats.PassedCount > 0 && stats.FailedCount > 0, "demo data should contain both passes and fails")
    Assert.True(students |> List.exists (fun s -> s.Grades.IsEmpty), "demo data should include an ungraded student")

[<Fact>]
let ``seeding happens once and never overwrites saved changes`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let repo = JsonRepository.create dir
        repo.SaveStudents [ student "S1" "Only" [] ] |> ok
        let _, students = JsonRepository.loadOrSeed dir |> ok
        Assert.Equal<string list>([ "S1" ], students |> List.map (fun s -> s.Id)))

[<Fact>]
let ``an intentionally empty student list is not re-seeded`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        (JsonRepository.create dir).SaveStudents [] |> ok
        let _, students = JsonRepository.loadOrSeed dir |> ok
        Assert.Empty students)

[<Fact>]
let ``a corrupt file is reported and left untouched by loadOrSeed`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore // a real installation has both files
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ broken")
        match JsonRepository.loadOrSeed dir with
        | Error(CorruptFile _) -> ()
        | other -> failwithf "Expected CorruptFile but got %A" other
        Assert.Equal("{ broken", File.ReadAllText path))
