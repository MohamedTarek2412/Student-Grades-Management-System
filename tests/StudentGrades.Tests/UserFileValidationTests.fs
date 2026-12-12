module UserFileValidationTests

open System
open System.IO
open System.Text.Json
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open StudentGrades.App
open TestHelpers
open RepositoryTests

let private b64 (n: int) = Convert.ToBase64String(Array.zeroCreate<byte> n)
let private okHash = "600000$" + b64 32
let private okSalt = b64 16

let private js (s: string) = JsonSerializer.Serialize s

let private userJson (username: string) (hash: string) (salt: string) (role: string) =
    sprintf "{ \"Username\": %s, \"PasswordHash\": %s, \"Salt\": %s, \"Role\": %s }" (js username) (js hash) (js salt) (js role)

let private file (users: string list) = sprintf "{ \"Users\": [ %s ] }" (String.Join(", ", users))

/// Writes users.json with the content, then returns the load result and checks the file is untouched.
let private load (content: string) =
    let mutable result = Unchecked.defaultof<_>
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let path = JsonRepository.usersPath dir
        File.WriteAllText(path, content)
        result <- JsonRepository.loadUsers path
        Assert.Equal(content, File.ReadAllText path))
    result

let private isCorrupt r =
    match r with
    | Error(CorruptFile _) -> true
    | _ -> false

[<Fact>]
let ``a well-formed user file loads`` () =
    let r = load (file [ userJson "admin" okHash okSalt "Admin"; userJson "viewer" ("100000$" + b64 32) okSalt "Viewer" ])
    Assert.Equal(2, (r |> ok).Length)

[<Fact>]
let ``usernames are trimmed on load and the 64 character limit is accepted`` () =
    let long = String('u', Constants.MaxUsernameLength)
    let users = load (file [ userJson "  admin " okHash okSalt "Admin"; userJson long okHash okSalt "Viewer" ]) |> ok
    Assert.Equal("admin", users.[0].Username)
    Assert.Equal(long, users.[1].Username)

[<Fact>]
let ``arabic usernames load`` () =
    Assert.True((load (file [ userJson "مدير" okHash okSalt "Admin" ])).IsOk)

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("ad\nmin")>]
[<InlineData("ad\tmin")>]
[<InlineData("ad\u200Bmin")>]
[<InlineData("\u202Eadmin")>]
[<InlineData("admin\u200F")>]
let ``invalid usernames make the file corrupt`` (username: string) =
    Assert.True(isCorrupt (load (file [ userJson username okHash okSalt "Admin" ])))

[<Fact>]
let ``an over-long username makes the file corrupt`` () =
    Assert.True(isCorrupt (load (file [ userJson (String('u', Constants.MaxUsernameLength + 1)) okHash okSalt "Admin" ])))

[<Theory>]
[<InlineData("")>]
[<InlineData("garbage")>]
[<InlineData("600000$")>]
[<InlineData("600000$AAAA")>]
[<InlineData("999$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("2000001$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("abc$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("not base64!")>]
let ``a malformed password hash makes the file corrupt`` (hash: string) =
    Assert.True(isCorrupt (load (file [ userJson "admin" hash okSalt "Admin" ])))

[<Theory>]
[<InlineData("")>]
[<InlineData("###")>]
[<InlineData("AAAAAA==")>]
[<InlineData("not-base64")>]
let ``a malformed salt makes the file corrupt`` (salt: string) =
    Assert.True(isCorrupt (load (file [ userJson "admin" okHash salt "Admin" ])))

[<Fact>]
let ``oversized hash or salt text makes the file corrupt`` () =
    Assert.True(isCorrupt (load (file [ userJson "admin" (String('A', 5000)) okSalt "Admin" ])))
    Assert.True(isCorrupt (load (file [ userJson "admin" okHash (String('A', 5000)) "Admin" ])))

[<Theory>]
[<InlineData("")>]
[<InlineData("admin")>]
[<InlineData("Root")>]
[<InlineData("ADMIN")>]
let ``an unknown role makes the file corrupt`` (role: string) =
    Assert.True(isCorrupt (load (file [ userJson "admin" okHash okSalt role ])))

[<Fact>]
let ``wrong JSON types and missing fields never throw`` () =
    for content in
        [ """{ "Users": [ { "Username": 5, "PasswordHash": "x", "Salt": "y", "Role": "Admin" } ] }"""
          """{ "Users": [ { "Username": "a" } ] }"""
          """{ "Users": [ { } ] }"""
          """{ "Users": "nope" }"""
          """{ "Users": [ [ ] ] }"""
          """[ 1, 2, 3 ]"""
          """{ "Users": [ { "Username": "a", "PasswordHash": null, "Salt": null, "Role": null } ] }""" ] do
        Assert.True(isCorrupt (load content), content)

[<Fact>]
let ``duplicate usernames differing only in case are still rejected`` () =
    Assert.True(isCorrupt (load (file [ userJson "admin" okHash okSalt "Admin"; userJson "ADMIN" okHash okSalt "Viewer" ])))

[<Fact>]
let ``startup reports an invalid user record as corrupt and offers the backup`` () =
    withTempDir (fun dir ->
        JsonRepository.loadOrSeed dir |> ok |> ignore
        let path = JsonRepository.usersPath dir
        let a = Auth.createUser "admin" "old-pass" Admin
        JsonRepository.saveUsers path [ a ] |> ok
        JsonRepository.saveUsers path [ Auth.createUser "admin" "new-pass" Admin ] |> ok
        let damaged = file [ userJson "admin" "garbage-hash" okSalt "Admin" ]
        File.WriteAllText(path, damaged)
        let prompts = ResizeArray<string>()
        match Startup.loadData dir (fun p -> prompts.Add p; true) ignore with
        | Ready(users, _) ->
            Assert.Equal(1, prompts.Count)
            Assert.True((Auth.login users "admin" "old-pass").IsOk)
            let kept = Directory.GetFiles(dir, "users.json.corrupt-*")
            Assert.Equal(1, kept.Length)
            Assert.Equal(damaged, File.ReadAllText kept.[0])
        | Failed m -> failwith m)

[<Fact>]
let ``loadOrSeed returns an error for an invalid user file instead of throwing`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        File.WriteAllText(JsonRepository.usersPath dir, file [ userJson "admin" "bad" "bad" "Admin" ])
        Assert.True(isCorrupt (JsonRepository.loadOrSeed dir |> Result.map ignore)))

// ---- N7: sloppy iteration counts in users.json make the file corrupt ----

[<Theory>]
[<InlineData(" 600000")>]
[<InlineData("600000 ")>]
[<InlineData("+600000")>]
[<InlineData("-600000")>]
[<InlineData("\t600000")>]
[<InlineData("6e5")>]
[<InlineData("600,000")>]
[<InlineData("600000.0")>]
[<InlineData("٦٠٠٠٠٠")>]
let ``a user file with a sloppy iteration count is corrupt`` (prefix: string) =
    Assert.True(isCorrupt (load (file [ userJson "admin" (prefix + "$" + b64 32) okSalt "Admin" ])))

[<Fact>]
let ``canonical iteration counts and legacy hashes still load`` () =
    let users =
        load (file [ userJson "a" ("600000$" + b64 32) okSalt "Admin"
                     userJson "b" ("100000$" + b64 32) okSalt "Viewer"
                     userJson "c" (b64 32) okSalt "Viewer" ])
        |> ok
    Assert.Equal(3, users.Length)

[<Theory>]
[<InlineData(" ")>]
[<InlineData("\t")>]
[<InlineData("\n")>]
let ``a user file with whitespace inside hash or salt Base64 is corrupt`` (ws: string) =
    let hashB64 = b64 32
    let badHashes =
        [ "600000$" + ws + hashB64
          "600000$" + hashB64.Substring(0, 4) + ws + hashB64.Substring(4)
          "600000$" + hashB64 + ws
          ws + hashB64
          hashB64.Substring(0, 4) + ws + hashB64.Substring(4)
          hashB64 + ws ]
    for h in badHashes do
        Assert.True(isCorrupt (load (file [ userJson "admin" h okSalt "Admin" ])), h)

    let badSalts =
        [ ws + okSalt
          okSalt.Substring(0, 4) + ws + okSalt.Substring(4)
          okSalt + ws ]
    for s in badSalts do
        Assert.True(isCorrupt (load (file [ userJson "admin" okHash s "Admin" ])), s)
