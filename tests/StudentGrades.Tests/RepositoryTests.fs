module RepositoryTests

open System
open System.IO
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open TestHelpers

/// Runs a test with a fresh, isolated temp directory that is always cleaned up.
let withTempDir (f: string -> unit) =
    let dir = Path.Combine(Path.GetTempPath(), "sgms-tests-" + Guid.NewGuid().ToString("N"))
    try
        f dir
    finally
        if Directory.Exists dir then Directory.Delete(dir, true)

let private sample =
    [ student "S1" "Ann Ünï \"Q\"" [ "Math", 87.35; "Art", 60.0; "Física", 100.0 ]
      student "S2" "Bob" []
      student "S3" "Cy" [ "Math", 0.0 ] ]

let private isCorrupt r =
    match r with
    | Error(CorruptFile _) -> true
    | _ -> false

// ---- round trips ----

[<Fact>]
let ``students survive a save and load round trip unchanged`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path sample |> ok
        let loaded = JsonRepository.loadStudents path |> ok
        Assert.Equal<Student list>(sample, loaded))

[<Fact>]
let ``round trip keeps order, ids, names, courses and exact scores`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        repo.SaveStudents sample |> ok
        let loaded = repo.LoadStudents() |> ok
        Assert.Equal<string list>([ "S1"; "S2"; "S3" ], loaded |> List.map (fun s -> s.Id))
        Assert.Equal(87.35, loaded.[0].Grades.[0].Score)
        Assert.Equal("Física", loaded.[0].Grades.[2].Course))

[<Fact>]
let ``users survive a round trip and passwords still verify`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        let users = [ Auth.createUser "admin" "pw1" Admin; Auth.createUser "viewer" "pw2" Viewer ]
        repo.SaveUsers users |> ok
        let loaded = repo.LoadUsers() |> ok
        Assert.Equal<User list>(users, loaded)
        Assert.Equal(Admin, (Auth.login loaded "admin" "pw1" |> ok).Role)
        Assert.Equal(Error InvalidCredentials, Auth.login loaded "admin" "wrong"))

[<Fact>]
let ``save creates the directory when it does not exist`` () =
    withTempDir (fun dir ->
        let nested = Path.Combine(dir, "a", "b")
        JsonRepository.saveStudents (JsonRepository.studentsPath nested) sample |> ok
        Assert.True(File.Exists(JsonRepository.studentsPath nested)))

// ---- missing / empty ----

[<Fact>]
let ``missing files load as empty lists and are not created`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        Assert.Empty(repo.LoadStudents() |> ok)
        Assert.Empty(repo.LoadUsers() |> ok)
        Assert.False(Directory.Exists dir))

[<Fact>]
let ``empty database saves and loads as an empty list`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        repo.SaveStudents [] |> ok
        Assert.True(File.Exists(JsonRepository.studentsPath dir))
        Assert.Empty(repo.LoadStudents() |> ok))

[<Fact>]
let ``student with no grades is preserved`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        repo.SaveStudents [ student "S9" "Solo" [] ] |> ok
        Assert.Empty((repo.LoadStudents() |> ok).[0].Grades))

// ---- corrupted / invalid ----

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("not json at all")>]
[<InlineData("{ \"Students\": [ { \"Id\": ")>]
[<InlineData("null")>]
[<InlineData("{}")>]
[<InlineData("[]")>]
[<InlineData("{ \"Students\": 5 }")>]
let ``malformed or wrongly shaped student files are reported as corrupt`` (content: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, content)
        Assert.True(isCorrupt (JsonRepository.loadStudents path))
        Assert.Equal(content, File.ReadAllText path)) // never modified

[<Theory>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": 150 } ] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": -1 } ] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"\", \"Name\": \"A\", \"Grades\": [] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"\", \"Grades\": [] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [] }, { \"Id\": \"s1\", \"Name\": \"B\", \"Grades\": [] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": 1 }, { \"Course\": \"m\", \"Score\": 2 } ] } ] }")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": \"high\" } ] } ] }")>]
let ``files that break the data rules are reported as corrupt`` (content: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, content)
        Assert.True(isCorrupt (JsonRepository.loadStudents path)))

[<Fact>]
let ``a student with a missing Grades field loads with no grades`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\" } ] }")
        let loaded = JsonRepository.loadStudents path |> ok
        Assert.Empty(loaded.[0].Grades))

[<Theory>]
[<InlineData("garbage")>]
[<InlineData("{}")>]
[<InlineData("{ \"Users\": [ { \"Username\": \"a\", \"PasswordHash\": \"h\", \"Salt\": \"s\", \"Role\": \"Root\" } ] }")>]
[<InlineData("{ \"Users\": [ { \"Username\": \"\", \"PasswordHash\": \"h\", \"Salt\": \"s\", \"Role\": \"Admin\" } ] }")>]
[<InlineData("{ \"Users\": [ { \"Username\": \"a\", \"PasswordHash\": \"\", \"Salt\": \"s\", \"Role\": \"Admin\" } ] }")>]
[<InlineData("{ \"Users\": [ { \"Username\": \"a\", \"PasswordHash\": \"h\", \"Salt\": \"s\", \"Role\": \"Admin\" }, { \"Username\": \"A\", \"PasswordHash\": \"h\", \"Salt\": \"s\", \"Role\": \"Viewer\" } ] }")>]
let ``invalid user files are reported as corrupt`` (content: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.usersPath dir
        File.WriteAllText(path, content)
        Assert.True(isCorrupt (JsonRepository.loadUsers path)))

[<Fact>]
let ``a path that is a directory gives an IoFailure not an exception`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        Directory.CreateDirectory path |> ignore // students.json is a folder
        match JsonRepository.saveStudents path sample with
        | Error(IoFailure _) -> ()
        | other -> failwithf "Expected IoFailure but got %A" other)

// ---- safe writing ----

[<Fact>]
let ``saving twice keeps a backup of the previous version and no temp file`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path [ student "S1" "First" [] ] |> ok
        JsonRepository.saveStudents path [ student "S1" "Second" [] ] |> ok
        Assert.Equal("Second", (JsonRepository.loadStudents path |> ok).[0].Name)
        Assert.Contains("First", File.ReadAllText(path + ".bak"))
        Assert.False(File.Exists(path + ".tmp")))

[<Fact>]
let ``a leftover temp file from a crashed save does not affect loading`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path sample |> ok
        File.WriteAllText(path + ".tmp", "half-written garbage")
        Assert.Equal<Student list>(sample, JsonRepository.loadStudents path |> ok)
        JsonRepository.saveStudents path sample |> ok // next save overwrites the stale temp
        Assert.False(File.Exists(path + ".tmp")))

// ---- security / separation ----

[<Fact>]
let ``authentication data and student data are in separate files`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        repo.SaveUsers [ Auth.createUser "admin" "SuperSecret99" Admin ] |> ok
        repo.SaveStudents sample |> ok
        let users = File.ReadAllText(JsonRepository.usersPath dir)
        let students = File.ReadAllText(JsonRepository.studentsPath dir)
        Assert.True(JsonRepository.usersPath dir <> JsonRepository.studentsPath dir)
        Assert.DoesNotContain("SuperSecret99", users)
        Assert.DoesNotContain("PasswordHash", students)
        Assert.DoesNotContain("Salt", students)
        Assert.DoesNotContain("Grades", users))

// ---- N4 / N5 through the data files ----

[<Fact>]
let ``arabic and persian text survives a save and load unchanged`` () =
    withTempDir (fun dir ->
        let students =
            [ student "س-١٠٠١" "أمينة خليل" [ "الرياضيات", 91.5 ]
              student "S2" "می\u200Cخواهم" [ "مُحَمَّد", 70.0 ] ]
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path students |> ok
        Assert.Equal<Student list>(students, JsonRepository.loadStudents path |> ok))

[<Theory>]
[<InlineData("S\\u200B1")>]
[<InlineData("\\u202ES1")>]
[<InlineData("S1\\uFEFF")>]
let ``a file whose id hides an invisible character is corrupt`` (escapedId: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        let content = "{ \"Students\": [ { \"Id\": \"" + escapedId + "\", \"Name\": \"A\", \"Grades\": [] } ] }"
        File.WriteAllText(path, content)
        Assert.True(isCorrupt (JsonRepository.loadStudents path))
        Assert.Equal(content, File.ReadAllText path))

[<Fact>]
let ``a negative zero score in a file is loaded as plain zero`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": -0 } ] } ] }")
        let score = (JsonRepository.loadStudents path |> ok).Head.Grades.Head.Score
        Assert.Equal(0.0, score)
        Assert.False(Double.IsNegative score))

[<Fact>]
let ``loading a path that is a directory gives an IoFailure not an empty list`` () =
    withTempDir (fun dir ->
        let studentsDir = JsonRepository.studentsPath dir
        let usersDir = JsonRepository.usersPath dir
        Directory.CreateDirectory studentsDir |> ignore
        Directory.CreateDirectory usersDir |> ignore
        match JsonRepository.loadStudents studentsDir with
        | Error(IoFailure(p, _)) -> Assert.Equal(studentsDir, p)
        | other -> failwithf "Expected IoFailure for students directory but got %A" other
        match JsonRepository.loadUsers usersDir with
        | Error(IoFailure(p, _)) -> Assert.Equal(usersDir, p)
        | other -> failwithf "Expected IoFailure for users directory but got %A" other)

[<Fact>]
let ``loadOrSeed when the data folder path is actually a file returns IoFailure`` () =
    withTempDir (fun path ->
        File.WriteAllText(path, "not a directory")
        try
            match JsonRepository.loadOrSeed path with
            | Error(IoFailure(p, _)) -> Assert.Equal(path, p)
            | other -> failwithf "Expected IoFailure but got %A" other
        finally
            if File.Exists path then File.Delete path)
