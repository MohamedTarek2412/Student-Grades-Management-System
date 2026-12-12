module UsersMissingTests

open System
open System.IO
open System.Security.Cryptography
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
    let outcome = Startup.loadData dir (fun p -> probe.Prompts.Add p; answer) (fun n -> probe.Notices.Add n)
    outcome, probe

let private validStudentsJson = "{ \"Students\": [ { \"Id\": \"S1\", \"Name\": \"A\", \"Grades\": [] } ] }"

let private isUsersMissing r =
    match r with
    | Error(UsersMissing _) -> true
    | _ -> false

/// A normal, already-used installation: both files exist.
let private install (dir: string) = JsonRepository.loadOrSeed dir |> ok |> ignore

let private snapshot (dir: string) =
    Directory.GetFiles dir
    |> Array.filter (fun f -> not (f.EndsWith "app.lock"))
    |> Array.sort
    |> Array.map (fun f -> Path.GetFileName f, File.ReadAllText f)

// ============ a genuinely NEW data folder still initialises normally ============

let private assertFreshInstall (dir: string) =
    match JsonRepository.loadOrSeed dir with
    | Ok(users, students) ->
        Assert.Equal(2, users.Length)
        Assert.True(students.Length >= 5)
        Assert.Equal(Admin, (Auth.login users Seed.AdminUsername Seed.AdminPassword |> ok).Role)
        Assert.Equal(Viewer, (Auth.login users Seed.ViewerUsername Seed.ViewerPassword |> ok).Role)
        Assert.True(File.Exists(JsonRepository.usersPath dir) && File.Exists(JsonRepository.studentsPath dir))
    | Error e -> failwithf "a new folder must initialise, got %A" e

[<Fact>]
let ``a data folder that does not exist yet is initialised`` () =
    withTempDir (fun dir ->
        Assert.False(Directory.Exists dir)
        assertFreshInstall dir)

[<Fact>]
let ``an empty data folder is initialised`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        assertFreshInstall dir)

[<Fact>]
let ``the lock file that exists at every real startup does not count as an earlier installation`` () =
    withTempDir (fun dir ->
        match InstanceLock.tryAcquire dir with // exactly what Program.main does before loading
        | Ok lock ->
            use _l = lock
            assertFreshInstall dir
        | Error e -> failwithf "%A" e)

[<Fact>]
let ``leftover temp files and unrelated files do not block a first run`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        File.WriteAllText(Path.Combine(dir, "users.json.tmp"), "half written")
        File.WriteAllText(Path.Combine(dir, "students.json.tmp"), "half written")
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "unrelated")
        assertFreshInstall dir)

[<Fact>]
let ``startup on a new folder works without any question`` () =
    withTempDir (fun dir ->
        match run dir true with
        | Ready(users, students), probe ->
            Assert.Equal(2, users.Length)
            Assert.True(students.Length >= 5)
            Assert.Empty probe.Prompts
        | Failed m, _ -> failwith m)

[<Fact>]
let ``a first run interrupted after users.json was written finishes by creating the students`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let usersFile = JsonRepository.usersPath dir
        JsonRepository.saveUsers usersFile (Seed.defaultUsers ()) |> ok // crashed before students.json
        let before = File.ReadAllText usersFile
        assertFreshInstall dir
        Assert.Equal(before, File.ReadAllText usersFile))

[<Fact>]
let ``deleting the whole data folder gives a fresh installation again`` () =
    withTempDir (fun dir ->
        install dir
        Directory.Delete(dir, true)
        assertFreshInstall dir)

// ============ N9: users.json missing in an EXISTING installation, no backup ============

[<Fact>]
let ``a missing users file without a backup is not recreated`` () =
    withTempDir (fun dir ->
        install dir
        let usersFile = JsonRepository.usersPath dir
        File.Delete usersFile
        let before = snapshot dir
        match JsonRepository.loadOrSeed dir with
        | Error(UsersMissing p) -> Assert.Equal(usersFile, p)
        | other -> failwithf "expected UsersMissing, got %A" other
        Assert.False(File.Exists usersFile)
        Assert.Equal<(string * string) array>(before, snapshot dir)) // nothing created, nothing changed

[<Fact>]
let ``startup stops safely and explains that the user database is missing`` () =
    withTempDir (fun dir ->
        install dir
        File.Delete(JsonRepository.usersPath dir)
        let before = snapshot dir
        match run dir true with
        | Failed message, probe ->
            Assert.Empty probe.Prompts // nothing to restore, so no question
            Assert.Contains("user database", message)
            Assert.Contains("users.json", message)
            Assert.Contains("not recreated", message)
            Assert.Contains("Your files were not changed", message)
        | Ready _, _ -> failwith "must not start without a user database"
        Assert.False(File.Exists(JsonRepository.usersPath dir))
        Assert.Equal<(string * string) array>(before, snapshot dir))

[<Fact>]
let ``repeated start attempts keep failing and keep changing nothing`` () =
    withTempDir (fun dir ->
        install dir
        File.Delete(JsonRepository.usersPath dir)
        let before = snapshot dir
        for _ in 1..3 do
            match run dir true with
            | Failed _, _ -> ()
            | Ready _, _ -> failwith "must not start"
        Assert.Equal<(string * string) array>(before, snapshot dir))

[<Fact>]
let ``the default accounts are never available after users.json disappeared`` () =
    withTempDir (fun dir ->
        install dir
        File.Delete(JsonRepository.usersPath dir)
        // whatever happens, no way to load the demo admin
        Assert.True(isUsersMissing (JsonRepository.loadOrSeed dir))
        Assert.Empty((JsonRepository.create dir).LoadUsers() |> ok)) // a missing file loads as "no users"

[<Fact>]
let ``restoring users.json from a copy makes the installation start again`` () =
    withTempDir (fun dir ->
        install dir
        let usersFile = JsonRepository.usersPath dir
        let copy = File.ReadAllText usersFile
        File.Delete usersFile
        Assert.True(isUsersMissing (JsonRepository.loadOrSeed dir))
        File.WriteAllText(usersFile, copy) // the user puts their copy back
        match run dir true with
        | Ready(users, students), _ ->
            Assert.True((Auth.login users Seed.AdminUsername Seed.AdminPassword).IsOk)
            Assert.True(students.Length >= 5)
        | Failed m, _ -> failwith m)

[<Theory>]
[<InlineData("students.json.bak")>]
[<InlineData("users.json.corrupt-20260101-120000")>]
[<InlineData("students.json.corrupt-20260101-120000")>]
let ``other traces of an earlier installation also prevent re-creating users`` (traceFile: string) =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        // only a trace file exists; users.json and students.json are both gone
        File.WriteAllText(Path.Combine(dir, traceFile), validStudentsJson)
        let result = JsonRepository.loadOrSeed dir
        match traceFile with
        | "students.json.bak" ->
            // a missing students.json with its backup is the recovery case (checked first)
            Assert.True((match result with Error(MissingWithBackup _) -> true | _ -> false), sprintf "%A" result)
        | _ -> Assert.True(isUsersMissing result, sprintf "%A" result)
        Assert.False(File.Exists(JsonRepository.usersPath dir)) // nothing was created
        Assert.False(File.Exists(JsonRepository.studentsPath dir)))

[<Fact>]
let ``an existing installation with users.json but no students file still gets sample students`` () =
    withTempDir (fun dir ->
        install dir
        let usersFile = JsonRepository.usersPath dir
        let before = File.ReadAllText usersFile
        File.Delete(JsonRepository.studentsPath dir) // unchanged behaviour, not part of N9
        match JsonRepository.loadOrSeed dir with
        | Ok(_, students) -> Assert.True(students.Length >= 5)
        | Error e -> failwithf "%A" e
        Assert.Equal(before, File.ReadAllText usersFile))

// ============ the existing recovery behaviour with a backup is preserved ============

let private usersWithBackup (dir: string) =
    install dir
    let usersFile = JsonRepository.usersPath dir
    JsonRepository.saveUsers usersFile [ Auth.createUser "admin" "old-pass" Admin ] |> ok
    JsonRepository.saveUsers usersFile [ Auth.createUser "admin" "new-pass" Admin ] |> ok // .bak = old-pass
    usersFile

[<Fact>]
let ``a missing users file with a valid backup still offers the restore`` () =
    withTempDir (fun dir ->
        let usersFile = usersWithBackup dir
        File.Delete usersFile
        Assert.True((match JsonRepository.loadOrSeed dir with Error(MissingWithBackup _) -> true | _ -> false))
        match run dir true with
        | Ready(users, _), probe ->
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("missing", probe.Prompts.[0])
            Assert.True((Auth.login users "admin" "old-pass").IsOk)
            Assert.True((Auth.login users Seed.AdminUsername Seed.AdminPassword).IsError) // demo admin not created
        | Failed m, _ -> failwith m)

[<Fact>]
let ``declining the restore of users.json changes nothing`` () =
    withTempDir (fun dir ->
        let usersFile = usersWithBackup dir
        File.Delete usersFile
        let before = snapshot dir
        match run dir false with
        | Failed message, probe ->
            Assert.Equal(1, probe.Prompts.Count)
            Assert.Contains("Nothing was changed", message)
        | Ready _, _ -> failwith "must not start"
        Assert.False(File.Exists usersFile)
        Assert.Equal<(string * string) array>(before, snapshot dir))

[<Fact>]
let ``a missing users file with a damaged backup is not offered and not recreated`` () =
    withTempDir (fun dir ->
        let usersFile = usersWithBackup dir
        File.Delete usersFile
        File.WriteAllText(usersFile + ".bak", "damaged")
        match run dir true with
        | Failed message, probe ->
            Assert.Empty probe.Prompts
            Assert.Contains("No backup can be used", message)
        | Ready _, _ -> failwith "must not start"
        Assert.False(File.Exists usersFile)
        Assert.Equal("damaged", File.ReadAllText(usersFile + ".bak")))

// ============ existing installations and legacy hashes keep working ============

let private legacyUser (name: string) (password: string) (role: Role) : User =
    let salt = RandomNumberGenerator.GetBytes 16
    { Username = name
      PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32))
      Salt = Convert.ToBase64String salt
      Role = role }

[<Fact>]
let ``an installation written by the first version starts and upgrades its hash on sign-in`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let repo = JsonRepository.create dir
        repo.SaveUsers [ legacyUser "legacy" "legacy-pass" Admin; legacyUser "reader" "read-pass" Viewer ] |> ok
        repo.SaveStudents goodA |> ok
        match run dir true with
        | Ready(users, students), probe ->
            Assert.Empty probe.Prompts
            Assert.Equal<Student list>(goodA, students)
            let user = Auth.login users "legacy" "legacy-pass" |> ok
            Assert.Equal(Admin, user.Role)
            let upgraded = Startup.upgradeAfterLogin repo users user "legacy-pass"
            Assert.True(upgraded |> List.exists (fun u -> u.Username = "legacy" && u.PasswordHash.StartsWith "600000$"))
            // the other legacy account is untouched and still works; the file on disk matches
            Assert.True((Auth.login (repo.LoadUsers() |> ok) "reader" "read-pass").IsOk)
            Assert.True((Auth.login (repo.LoadUsers() |> ok) "legacy" "legacy-pass").IsOk)
        | Failed m, _ -> failwith m)

[<Fact>]
let ``an ordinary existing installation starts without questions and keeps its data`` () =
    withTempDir (fun dir ->
        install dir
        (JsonRepository.create dir).SaveStudents goodB |> ok
        let before = snapshot dir
        match run dir true with
        | Ready(_, students), probe ->
            Assert.Equal<Student list>(goodB, students)
            Assert.Empty probe.Prompts
        | Failed m, _ -> failwith m
        Assert.Equal<(string * string) array>(before, snapshot dir))

[<Fact>]
let ``the new error is described for the user`` () =
    let text = Messages.describeData (UsersMissing @"C:\data\users.json")
    Assert.Contains("users.json", text)
    Assert.Contains("missing", text)
    Assert.Contains("not recreated", text)

// ============ directory conflicts and folder scan access errors ============

[<Fact>]
let ``a directory named users.json is reported as IoFailure not UsersMissing`` () =
    withTempDir (fun dir ->
        install dir
        let usersDir = JsonRepository.usersPath dir
        File.Delete usersDir
        Directory.CreateDirectory usersDir |> ignore
        match JsonRepository.loadOrSeed dir with
        | Error(IoFailure(p, _)) -> Assert.Equal(usersDir, p)
        | other -> failwithf "expected IoFailure, got %A" other
        Assert.True(Directory.Exists usersDir))

[<Fact>]
let ``a directory named users.json with a backup is still reported as IoFailure`` () =
    withTempDir (fun dir ->
        let usersFile = usersWithBackup dir
        File.Delete usersFile
        Directory.CreateDirectory usersFile |> ignore
        match JsonRepository.loadOrSeed dir with
        | Error(IoFailure(p, _)) -> Assert.Equal(usersFile, p)
        | other -> failwithf "expected IoFailure, got %A" other)

[<Fact>]
let ``startup fails cleanly when users.json is a directory`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        Directory.CreateDirectory(JsonRepository.usersPath dir) |> ignore
        match run dir true with
        | Failed message, probe ->
            Assert.Empty probe.Prompts
            Assert.Contains("users.json", message)
        | Ready _, _ -> failwith "must not start when users.json is a directory")

[<Fact>]
let ``an unreadable data folder during installation scan returns IoFailure`` () =
    if OperatingSystem.IsWindows() then
        withTempDir (fun dir ->
            Directory.CreateDirectory dir |> ignore
            let info = DirectoryInfo dir
            let user = System.Security.Principal.WindowsIdentity.GetCurrent().User
            let denyRule =
                System.Security.AccessControl.FileSystemAccessRule(
                    user,
                    System.Security.AccessControl.FileSystemRights.ListDirectory,
                    System.Security.AccessControl.AccessControlType.Deny)
            let security = FileSystemAclExtensions.GetAccessControl info
            security.AddAccessRule denyRule
            FileSystemAclExtensions.SetAccessControl(info, security)
            try
                match JsonRepository.loadOrSeed dir with
                | Error(IoFailure(p, _)) -> Assert.Equal(dir, p)
                | other -> failwithf "expected IoFailure, got %A" other
            finally
                let restore = FileSystemAclExtensions.GetAccessControl info
                restore.RemoveAccessRule denyRule |> ignore
                FileSystemAclExtensions.SetAccessControl(info, restore))
