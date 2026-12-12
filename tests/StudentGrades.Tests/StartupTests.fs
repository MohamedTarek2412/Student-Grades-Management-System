module StartupTests

open System.IO
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open StudentGrades.App
open TestHelpers
open RepositoryTests

let private goodA = [ student "A1" "Alpha" [ "Math", 70.0 ] ]
let private goodB = [ student "B1" "Beta" [] ]

type private Probe() =
    member val Prompts = ResizeArray<string>()
    member val Notices = ResizeArray<string>()

let private run (dir: string) (answer: bool) =
    let probe = Probe()
    let outcome =
        Startup.loadData dir (fun prompt -> probe.Prompts.Add prompt; answer) (fun n -> probe.Notices.Add n)
    outcome, probe

let private twoVersions (path: string) (older: 'a list) (newer: 'a list) (save: string -> 'a list -> Result<unit, DataError>) =
    save path older |> ok
    save path newer |> ok

[<Fact>]
let ``healthy data starts without any questions`` () =
    withTempDir (fun dir ->
        match run dir true with
        | Ready(users, students), probe ->
            Assert.Equal(2, users.Length)
            Assert.True(students.Length >= 5)
            Assert.Empty probe.Prompts
        | Failed m, _ -> failwith m)

[<Fact>]
let ``declining the restore changes nothing`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        twoVersions path goodA goodB JsonRepository.saveStudents
        File.WriteAllText(path, "{ broken")
        match run dir false with
        | Failed message, probe ->
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("Nothing was changed", message)
            Assert.Equal("{ broken", File.ReadAllText path)
            Assert.Empty(Directory.GetFiles(dir, "*.corrupt-*"))
        | Ready _, _ -> failwith "must not start with damaged data")

[<Fact>]
let ``confirming restores the backup and keeps the damaged file`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        twoVersions path goodA goodB JsonRepository.saveStudents
        File.WriteAllText(path, "{ broken")
        match run dir true with
        | Ready(_, students), probe ->
            Assert.Equal<Student list>(goodA, students)
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("backup", probe.Prompts.[0])
            Assert.Contains(".corrupt-", probe.Prompts.[0])
            let kept = Directory.GetFiles(dir, "students.json.corrupt-*")
            Assert.Equal(1, kept.Length)
            Assert.Equal("{ broken", File.ReadAllText kept.[0])
            Assert.Contains(kept.[0], probe.Notices.[0])
        | Failed m, _ -> failwith m)

[<Fact>]
let ``without a usable backup the user is not asked and nothing is touched`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        File.WriteAllText(path, "{ broken")
        match run dir true with
        | Failed message, probe ->
            Assert.Empty probe.Prompts
            Assert.Contains("No backup can be used", message)
            Assert.Equal("{ broken", File.ReadAllText path)
        | Ready _, _ -> failwith "must not start")

[<Fact>]
let ``a damaged backup is not offered`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        twoVersions path goodA goodB JsonRepository.saveStudents
        File.WriteAllText(path + ".bak", "bad")
        File.WriteAllText(path, "{ broken")
        match run dir true with
        | Failed _, probe -> Assert.Empty probe.Prompts
        | Ready _, _ -> failwith "must not start")

[<Fact>]
let ``an empty users file is recovered from its backup`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.usersPath dir
        let admin = Auth.createUser "admin" "pw-one" Admin
        let other = Auth.createUser "admin" "pw-two" Admin
        twoVersions path [ admin ] [ other ] JsonRepository.saveUsers
        File.WriteAllText(path, "{ \"Users\": [] }")
        match run dir true with
        | Ready(users, _), probe ->
            Assert.Contains("no user accounts", probe.Prompts.[0])
            Assert.True((Auth.login users "admin" "pw-one").IsOk)
            Assert.Equal(1, Directory.GetFiles(dir, "users.json.corrupt-*").Length)
        | Failed m, _ -> failwith m)

[<Fact>]
let ``both files damaged are restored one at a time with a question each`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let sp = JsonRepository.studentsPath dir
        let up = JsonRepository.usersPath dir
        twoVersions sp goodA goodB JsonRepository.saveStudents
        twoVersions up [ Auth.createUser "admin" "x" Admin ] [ Auth.createUser "admin" "y" Admin ] JsonRepository.saveUsers
        File.WriteAllText(sp, "{ broken")
        File.WriteAllText(up, "{ broken")
        match run dir true with
        | Ready _, probe -> Assert.Equal(2, probe.Prompts.Count)
        | Failed m, _ -> failwith m)

[<Fact>]
let ``an unreadable data folder fails with a message`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        Directory.CreateDirectory(JsonRepository.studentsPath dir) |> ignore // a folder where the file should be
        match run dir true with
        | Failed message, probe ->
            Assert.NotEmpty message
            Assert.Empty probe.Prompts
        | Ready _, _ -> failwith "must not start")


// ---- upgrading old password hashes after login ----

open System
open System.Security.Cryptography

let private legacy (name: string) (password: string) (role: Role) : User =
    let salt = RandomNumberGenerator.GetBytes 16
    { Username = name
      PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32))
      Salt = Convert.ToBase64String salt
      Role = role }

[<Fact>]
let ``an old hash is upgraded and saved after a successful login`` () =
    withTempDir (fun dir ->
        let repo = JsonRepository.create dir
        let old = legacy "viewer" "view-pass" Viewer
        let other = Auth.createUser "admin" "admin-pass" Admin
        repo.SaveUsers [ other; old ] |> ok
        let users = repo.LoadUsers() |> ok
        let signedIn = Auth.login users "viewer" "view-pass" |> ok
        let updated = Startup.upgradeAfterLogin repo users signedIn "view-pass"
        // list and file both carry the new hash; roles and passwords unchanged
        let onDisk = repo.LoadUsers() |> ok
        Assert.Equal<User list>(updated, onDisk)
        let v = onDisk |> List.find (fun u -> u.Username = "viewer")
        Assert.StartsWith("600000$", v.PasswordHash)
        Assert.Equal(Viewer, v.Role)
        Assert.True((Auth.login onDisk "viewer" "view-pass").IsOk)
        Assert.True((Auth.login onDisk "admin" "admin-pass").IsOk)
        Assert.True(Result.isError (Auth.login onDisk "viewer" "wrong")))

[<Fact>]
let ``current hashes are left alone and nothing is saved`` () =
    let saves = ref 0
    let repo =
        { LoadUsers = fun () -> Ok []
          SaveUsers = fun _ -> saves.Value <- saves.Value + 1; Ok()
          LoadStudents = fun () -> Ok []
          SaveStudents = fun _ -> Ok() }
    let users = [ Auth.createUser "admin" "pw" Admin ]
    Assert.Equal<User list>(users, Startup.upgradeAfterLogin repo users users.Head "pw")
    Assert.Equal(0, saves.Value)

[<Fact>]
let ``a failed upgrade save does not break the login or lose accounts`` () =
    let repo =
        { LoadUsers = fun () -> Ok []
          SaveUsers = fun _ -> Error(IoFailure("users.json", "disk full"))
          LoadStudents = fun () -> Ok []
          SaveStudents = fun _ -> Ok() }
    let old = legacy "viewer" "view-pass" Viewer
    let users = [ old ]
    let result = Startup.upgradeAfterLogin repo users old "view-pass"
    Assert.Equal<User list>(users, result)
    Assert.True((Auth.login result "viewer" "view-pass").IsOk)

// ---- N2: missing main file while its backup exists ----

let private missingMain (dir: string) =
    JsonRepository.loadOrSeed dir |> ok |> ignore
    let path = JsonRepository.studentsPath dir
    twoVersions path goodA goodB JsonRepository.saveStudents // main = goodB, .bak = goodA
    File.Delete path
    path

[<Fact>]
let ``declining restore of a missing file changes nothing and does not seed demo data`` () =
    withTempDir (fun dir ->
        let path = missingMain dir
        let backupText = File.ReadAllText(path + ".bak")
        match run dir false with
        | Failed message, probe ->
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("missing", probe.Prompts.[0])
            Assert.Contains("Nothing was changed", message)
            Assert.False(File.Exists path)
            Assert.Equal(backupText, File.ReadAllText(path + ".bak"))
        | Ready _, _ -> failwith "must not start with demo data over a missing file")

[<Fact>]
let ``confirming restores the backup as the main file and leaves the backup untouched`` () =
    withTempDir (fun dir ->
        let path = missingMain dir
        let backupText = File.ReadAllText(path + ".bak")
        match run dir true with
        | Ready(_, students), probe ->
            Assert.Equal<Student list>(goodA, students)
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("restored", probe.Notices.[0])
            Assert.Equal(backupText, File.ReadAllText(path + ".bak"))
            Assert.Empty(Directory.GetFiles(dir, "*.corrupt-*")) // nothing damaged to keep
        | Failed m, _ -> failwith m)

[<Fact>]
let ``the audit scenario - delete students file, start, edit - no longer destroys the real backup`` () =
    withTempDir (fun dir ->
        let path = missingMain dir
        // answer Yes, then make the first change like a user would
        match run dir true with
        | Ready(users, students), _ ->
            let repo = JsonRepository.create dir
            let admin = Auth.createUser "admin" "pw" Admin
            let state = AppState(repo, admin, students)
            state.AddStudent("NEW1", "Added After Restore") |> ok
            // the data written before the deletion is still recoverable from the backup
            Assert.Contains("Alpha", File.ReadAllText(path + ".bak"))
            Assert.DoesNotContain("Amina", File.ReadAllText(path + ".bak")) // never replaced by demo data
        | Failed m, _ -> failwith m)

[<Fact>]
let ``a missing file whose backup is damaged is not offered and not seeded`` () =
    withTempDir (fun dir ->
        let path = missingMain dir
        File.WriteAllText(path + ".bak", "damaged backup")
        match run dir true with
        | Failed message, probe ->
            Assert.Empty probe.Prompts
            Assert.Contains("No backup can be used", message)
            Assert.False(File.Exists path)
            Assert.Equal("damaged backup", File.ReadAllText(path + ".bak"))
        | Ready _, _ -> failwith "must not start")

[<Fact>]
let ``a missing users file with a backup offers the backup instead of default accounts`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.usersPath dir
        twoVersions path [ Auth.createUser "admin" "old-pass" Admin ] [ Auth.createUser "admin" "new-pass" Admin ] JsonRepository.saveUsers
        File.Delete path
        match run dir true with
        | Ready(users, _), probe ->
            Assert.Contains("missing", probe.Prompts.[0])
            Assert.True((Auth.login users "admin" "old-pass").IsOk)
            Assert.True((Auth.login users "admin" "admin123").IsError) // default account not recreated
        | Failed m, _ -> failwith m)

// ---- N1: recovery is offered for null elements and the original file is preserved ----

[<Theory>]
[<InlineData("students", "{ \"Students\": [ null ] }")>]
[<InlineData("students", "{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [ null ] } ] }")>]
[<InlineData("users", "{ \"Users\": [ null ] }")>]
let ``null entries trigger the normal recovery flow and keep the damaged file`` (which: string, damage: string) =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = if which = "users" then JsonRepository.usersPath dir else JsonRepository.studentsPath dir
        if which = "users" then
            twoVersions path [ Auth.createUser "admin" "old" Admin ] [ Auth.createUser "admin" "new" Admin ] JsonRepository.saveUsers
        else
            twoVersions path goodA goodB JsonRepository.saveStudents
        File.WriteAllText(path, damage)
        match run dir true with
        | Ready _, probe ->
            Assert.Equal(1, probe.Prompts.Count)                     // recovery was offered
            Assert.Contains("null", probe.Prompts.[0])
            let kept = Directory.GetFiles(dir, Path.GetFileName path + ".corrupt-*")
            Assert.Equal(1, kept.Length)
            Assert.Equal(damage, File.ReadAllText kept.[0])          // original preserved
        | Failed m, _ -> failwith m)

[<Fact>]
let ``declining after a null-entry error changes nothing and does not crash`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.studentsPath dir
        twoVersions path goodA goodB JsonRepository.saveStudents
        File.WriteAllText(path, "{ \"Students\": [ null ] }")
        match run dir false with
        | Failed message, _ ->
            Assert.Contains("Nothing was changed", message)
            Assert.Equal("{ \"Students\": [ null ] }", File.ReadAllText path)
        | Ready _, _ -> failwith "must not start")
