module RecoveryTests

open System.IO
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open TestHelpers
open RepositoryTests

let private goodA = [ student "A1" "Alpha" [ "Math", 70.0 ] ]
let private goodB = [ student "B1" "Beta" [ "Art", 55.0 ]; student "B2" "Bravo" [] ]

/// students.json holds `goodB`, students.json.bak holds `goodA`.
let private withTwoVersions (dir: string) =
    let path = JsonRepository.studentsPath dir
    JsonRepository.saveStudents path goodA |> ok
    JsonRepository.saveStudents path goodB |> ok
    path

let private preservedFiles (path: string) =
    Directory.GetFiles(Path.GetDirectoryName path, Path.GetFileName path + ".corrupt-*")

[<Fact>]
let ``a valid backup is offered with its record count`` () =
    withTempDir (fun dir ->
        let path = withTwoVersions dir
        File.WriteAllText(path, "{ broken")
        let offer = Recovery.findBackup StudentsFile path |> ok
        Assert.Equal(1, offer.RecordCount)
        Assert.Equal(path + ".bak", offer.BackupPath))

[<Fact>]
let ``no backup or a damaged backup is not offered`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path goodA |> ok // first save: no .bak yet
        Assert.True(Result.isError (Recovery.findBackup StudentsFile path))
        JsonRepository.saveStudents path goodB |> ok
        File.WriteAllText(path + ".bak", "garbage")
        Assert.True(Result.isError (Recovery.findBackup StudentsFile path)))

[<Fact>]
let ``restore puts the backup in place and keeps the damaged file`` () =
    withTempDir (fun dir ->
        let path = withTwoVersions dir
        let backupText = File.ReadAllText(path + ".bak")
        File.WriteAllText(path, "{ broken")
        let preserved = Recovery.restoreFromBackup StudentsFile path |> ok |> Option.get
        Assert.Equal<Student list>(goodA, JsonRepository.loadStudents path |> ok)
        Assert.Equal("{ broken", File.ReadAllText preserved) // evidence kept
        Assert.Contains(".corrupt-", preserved)
        Assert.Equal(backupText, File.ReadAllText(path + ".bak")) // backup untouched
        Assert.False(File.Exists(path + ".restore.tmp")))

[<Fact>]
let ``restore without a usable backup changes nothing`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ broken")
        Assert.True(Result.isError (Recovery.restoreFromBackup StudentsFile path))
        Assert.Equal("{ broken", File.ReadAllText path)
        Assert.Empty(preservedFiles path)
        // damaged backup as well
        File.WriteAllText(path + ".bak", "also broken")
        Assert.True(Result.isError (Recovery.restoreFromBackup StudentsFile path))
        Assert.Equal("{ broken", File.ReadAllText path)
        Assert.Equal("also broken", File.ReadAllText(path + ".bak"))
        Assert.Empty(preservedFiles path))

[<Fact>]
let ``restoring twice never overwrites an earlier preserved copy`` () =
    withTempDir (fun dir ->
        let path = withTwoVersions dir
        File.WriteAllText(path, "first damage")
        let p1 = Recovery.restoreFromBackup StudentsFile path |> ok |> Option.get
        File.WriteAllText(path, "second damage")
        let p2 = Recovery.restoreFromBackup StudentsFile path |> ok |> Option.get
        Assert.NotEqual<string>(p1, p2)
        Assert.Equal("first damage", File.ReadAllText p1)
        Assert.Equal("second damage", File.ReadAllText p2))

[<Fact>]
let ``loading never restores or overwrites by itself`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore // a real installation has both files
        let path = withTwoVersions dir
        File.WriteAllText(path, "{ broken")
        match JsonRepository.loadOrSeed dir with
        | Error(CorruptFile _) -> ()
        | other -> failwithf "expected CorruptFile, got %A" other
        Assert.Equal("{ broken", File.ReadAllText path)
        Assert.Empty(preservedFiles path))

// ---- users.json ----

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("{ broken")>]
[<InlineData("{ \"Users\": [] }")>]
[<InlineData("{}")>]
let ``empty or damaged users files are reported as corrupt and left untouched`` (content: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.usersPath dir
        File.WriteAllText(path, content)
        match JsonRepository.loadUsers path with
        | Error(CorruptFile _) -> ()
        | other -> failwithf "expected CorruptFile, got %A" other
        match JsonRepository.loadOrSeed dir with
        | Error(CorruptFile(p, _)) -> Assert.Equal(path, p)
        | other -> failwithf "expected CorruptFile, got %A" other
        Assert.Equal(content, File.ReadAllText path))

[<Fact>]
let ``a zero-byte users file is corrupt`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.usersPath dir
        File.WriteAllBytes(path, [||])
        Assert.True(Result.isError (JsonRepository.loadUsers path)))

[<Fact>]
let ``users backup can be restored and the accounts work again`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.usersPath dir
        let original = [ Auth.createUser "admin" "pw-one" Admin ]
        JsonRepository.saveUsers path original |> ok
        JsonRepository.saveUsers path [ Auth.createUser "admin" "pw-two" Admin ] |> ok // .bak = original
        File.WriteAllText(path, "{ \"Users\": [] }")
        let preserved = Recovery.restoreFromBackup UsersFile path |> ok |> Option.get
        let users = JsonRepository.loadUsers path |> ok
        Assert.True((Auth.login users "admin" "pw-one").IsOk)
        Assert.Contains("Users", File.ReadAllText preserved))

// ---- safe writing ----

[<Fact>]
let ``a failed save leaves the existing file intact and removes its temp file`` () =
    withTempDir (fun dir ->
        let path = withTwoVersions dir
        let before = File.ReadAllText path
        let backupBefore = File.ReadAllText(path + ".bak")
        // hold the file open exclusively so the swap cannot happen
        (use _held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)
         match JsonRepository.saveStudents path goodA with
         | Error(IoFailure _) -> ()
         | other -> failwithf "expected IoFailure, got %A" other
         Assert.False(File.Exists(path + ".tmp")))
        Assert.Equal(before, File.ReadAllText path)
        Assert.Equal(backupBefore, File.ReadAllText(path + ".bak"))
        Assert.Equal<Student list>(goodB, JsonRepository.loadStudents path |> ok))

[<Fact>]
let ``saved files are UTF-8 without a byte order mark`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path [ student "S1" "أمينة" [] ] |> ok
        let bytes = File.ReadAllBytes path
        Assert.False(bytes.Length >= 3 && bytes.[0] = 0xEFuy && bytes.[1] = 0xBBuy && bytes.[2] = 0xBFuy)
        Assert.Equal("أمينة", (JsonRepository.loadStudents path |> ok).[0].Name))

// ---- N2: main file missing while its backup exists ----

let private isMissingWithBackup r =
    match r with
    | Error(MissingWithBackup _) -> true
    | _ -> false

[<Fact>]
let ``a missing students file with a backup is not re-seeded and nothing is created`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        JsonRepository.saveStudents path goodA |> ok
        JsonRepository.saveStudents path goodB |> ok // .bak = goodA
        File.Delete path
        let backupText = File.ReadAllText(path + ".bak")
        match JsonRepository.loadOrSeed dir with
        | Error(MissingWithBackup p) -> Assert.Equal(path, p)
        | other -> failwithf "expected MissingWithBackup, got %A" other
        Assert.False(File.Exists path)                          // no demo data written
        Assert.False(File.Exists(JsonRepository.usersPath dir)) // nothing else seeded either
        Assert.Equal(backupText, File.ReadAllText(path + ".bak")))

[<Fact>]
let ``a missing users file with a backup is not re-seeded with default accounts`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.usersPath dir
        JsonRepository.saveUsers path [ Auth.createUser "admin" "first" Admin ] |> ok
        JsonRepository.saveUsers path [ Auth.createUser "admin" "second" Admin ] |> ok // .bak exists
        File.Delete path
        Assert.True(isMissingWithBackup (JsonRepository.loadOrSeed dir))
        Assert.False(File.Exists path)) // default admin/admin123 was NOT silently recreated

[<Fact>]
let ``a missing file without any backup is still seeded on first run`` () =
    withTempDir (fun dir ->
        match JsonRepository.loadOrSeed dir with
        | Ok(users, students) ->
            Assert.Equal(2, users.Length)
            Assert.True(students.Length >= 5)
        | Error e -> failwithf "%A" e)

[<Fact>]
let ``restoring over a missing file keeps the backup and has no damaged copy to keep`` () =
    withTempDir (fun dir ->
        let path = withTwoVersions dir // main = goodB, .bak = goodA
        File.Delete path
        let backupText = File.ReadAllText(path + ".bak")
        let preserved = Recovery.restoreFromBackup StudentsFile path |> ok
        Assert.Equal(None, preserved)
        Assert.Equal<Student list>(goodA, JsonRepository.loadStudents path |> ok)
        Assert.Equal(backupText, File.ReadAllText(path + ".bak"))
        Assert.Empty(preservedFiles path)
        Assert.False(File.Exists(path + ".restore.tmp")))

[<Fact>]
let ``restoring over a missing file fails safely when the backup is damaged`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path + ".bak", "garbage")
        Assert.True(Result.isError (Recovery.restoreFromBackup StudentsFile path))
        Assert.False(File.Exists path)
        Assert.Equal("garbage", File.ReadAllText(path + ".bak")))

// ---- N1: null elements inside otherwise valid JSON ----

let private corruptReason r =
    match r with
    | Error(CorruptFile(_, reason)) -> reason
    | other -> failwithf "expected CorruptFile, got %A" other

[<Theory>]
[<InlineData("{ \"Students\": [ null ] }", "student entry is null")>]
[<InlineData("{ \"Students\": [ null, null ] }", "student entry is null")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [] }, null ] }", "student entry is null")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ null ] } ] }", "grade entry is null")>]
[<InlineData("{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ { \"Course\": \"M\", \"Score\": 5 }, null ] } ] }", "grade entry is null")>]
let ``null students or grades are reported as a corrupt file`` (content: string, expected: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, content)
        Assert.Contains(expected, corruptReason (JsonRepository.loadStudents path))
        Assert.Equal(content, File.ReadAllText path)) // original kept for investigation

[<Theory>]
[<InlineData("{ \"Users\": [ null ] }")>]
[<InlineData("{ \"Users\": [ null, null ] }")>]
let ``null users are reported as a corrupt file`` (content: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.usersPath dir
        File.WriteAllText(path, content)
        Assert.Contains("user entry is null", corruptReason (JsonRepository.loadUsers path))
        Assert.Equal(content, File.ReadAllText path))

[<Fact>]
let ``a valid user followed by a null user is corrupt`` () =
    withTempDir (fun dir ->
        let path = JsonRepository.usersPath dir
        JsonRepository.saveUsers path [ Auth.createUser "admin" "pw" Admin ] |> ok
        let good = File.ReadAllText path
        let broken = good.Replace("]", ", null ]")
        File.WriteAllText(path, broken)
        Assert.Contains("user entry is null", corruptReason (JsonRepository.loadUsers path)))

[<Fact>]
let ``startup reports null entries as corrupt instead of throwing`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ \"Students\": [ null ] }")
        match JsonRepository.loadOrSeed dir with
        | Error(CorruptFile(p, _)) -> Assert.Equal(path, p)
        | other -> failwithf "expected CorruptFile, got %A" other
        Assert.Equal("{ \"Students\": [ null ] }", File.ReadAllText path))
