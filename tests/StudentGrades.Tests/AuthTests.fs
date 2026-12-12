module AuthTests

open Xunit
open StudentGrades.Core

let private users =
    [ Auth.createUser "admin" "admin123" Admin
      Auth.createUser "viewer" "view123" Viewer ]

[<Fact>]
let ``stored hash is not the password and salts differ`` () =
    let h1, s1 = Auth.hashPassword "secret"
    let h2, s2 = Auth.hashPassword "secret"
    Assert.True(("secret" <> h1))
    Assert.True((s1 <> s2))
    Assert.True((h1 <> h2))

[<Fact>]
let ``verifyPassword accepts right and rejects wrong password`` () =
    let h, s = Auth.hashPassword "secret"
    Assert.True(Auth.verifyPassword "secret" h s)
    Assert.False(Auth.verifyPassword "Secret" h s)
    Assert.False(Auth.verifyPassword "secret" "not-base64!" s)

[<Fact>]
let ``login succeeds with correct credentials and returns role`` () =
    let u = Auth.login users "admin" "admin123" |> TestHelpers.ok
    Assert.Equal(Admin, u.Role)
    let v = Auth.login users " VIEWER " "view123" |> TestHelpers.ok
    Assert.Equal(Viewer, v.Role)

[<Fact>]
let ``login fails identically for wrong password and unknown user`` () =
    Assert.Equal(Error InvalidCredentials, Auth.login users "admin" "nope")
    Assert.Equal(Error InvalidCredentials, Auth.login users "ghost" "admin123")
    Assert.Equal(Error InvalidCredentials, Auth.login users null null)

// ---- password hash format, legacy compatibility, upgrade ----

open System
open System.Diagnostics
open System.Security.Cryptography

/// A user as written by the first version of the app: bare Base64 hash, 100,000 iterations.
let private legacyUser (name: string) (password: string) (role: Role) : User =
    let salt = RandomNumberGenerator.GetBytes 16
    let hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32)
    { Username = name
      PasswordHash = Convert.ToBase64String hash
      Salt = Convert.ToBase64String salt
      Role = role }

[<Fact>]
let ``new hashes record 600000 iterations and are not marked for upgrade`` () =
    let u = Auth.createUser "a" "pw" Admin
    Assert.StartsWith("600000$", u.PasswordHash)
    Assert.Equal(600_000, Auth.CurrentIterations)
    Assert.False(Auth.needsUpgrade u)

[<Fact>]
let ``legacy 100000-iteration hashes still verify and log in`` () =
    let u = legacyUser "old" "oldpass" Viewer
    Assert.True(Auth.verifyPassword "oldpass" u.PasswordHash u.Salt)
    Assert.False(Auth.verifyPassword "other" u.PasswordHash u.Salt)
    Assert.Equal(Viewer, (Auth.login [ u ] "old" "oldpass" |> TestHelpers.ok).Role)
    Assert.True(Auth.needsUpgrade u)

[<Fact>]
let ``upgrading a legacy hash keeps username role and password`` () =
    let u = legacyUser "old" "oldpass" Viewer
    let up = Auth.upgradeHash u "oldpass"
    Assert.Equal("old", up.Username)
    Assert.Equal(Viewer, up.Role)
    Assert.StartsWith("600000$", up.PasswordHash)
    Assert.NotEqual<string>(u.Salt, up.Salt)
    Assert.False(Auth.needsUpgrade up)
    Assert.True((Auth.login [ up ] "old" "oldpass").IsOk)
    Assert.Equal(Error InvalidCredentials, Auth.login [ up ] "old" "wrong")

[<Theory>]
[<InlineData("0$AAAA")>]
[<InlineData("-5$AAAA")>]
[<InlineData("999$AAAA")>]
[<InlineData("2000001$AAAA")>]
[<InlineData("2147483648$AAAA")>]
[<InlineData("abc$AAAA")>]
[<InlineData("600000$not base64!")>]
[<InlineData("600000$AAAA$extra")>]
[<InlineData("$")>]
[<InlineData("")>]
let ``tampered or malformed stored hashes never verify and never hang`` (stored: string) =
    let salt = Convert.ToBase64String(RandomNumberGenerator.GetBytes 16)
    let sw = Stopwatch.StartNew()
    Assert.False(Auth.verifyPassword "pw" stored salt)
    let user = { Username = "x"; PasswordHash = stored; Salt = salt; Role = Admin }
    Assert.Equal(Error InvalidCredentials, Auth.login [ user ] "x" "pw")
    Assert.True(sw.Elapsed < TimeSpan.FromSeconds 5.0)

[<Fact>]
let ``bad salt text does not throw`` () =
    let h, _ = Auth.hashPassword "pw"
    Assert.False(Auth.verifyPassword "pw" h "###")

// ---- login behaviour ----

[<Fact>]
let ``unknown user and wrong password give the same error`` () =
    Assert.Equal(Auth.login users "admin" "wrong", Auth.login users "nobody" "wrong")

[<Fact>]
let ``login ignores username case and surrounding spaces but not password case`` () =
    Assert.True((Auth.login users "  ADMIN " "admin123").IsOk)
    Assert.True((Auth.login users "admin" "ADMIN123").IsError)
    Assert.True((Auth.login users "admin" " admin123").IsError)

[<Fact>]
let ``empty null and oversized credentials are rejected without throwing`` () =
    Assert.Equal(Error InvalidCredentials, Auth.login users "" "admin123")
    Assert.Equal(Error InvalidCredentials, Auth.login users "admin" "")
    Assert.Equal(Error InvalidCredentials, Auth.login users null "x")
    Assert.Equal(Error InvalidCredentials, Auth.login users "admin" (String('p', Constants.MaxPasswordLength + 1)))
    Assert.Equal(Error InvalidCredentials, Auth.login users (String('u', Constants.MaxUsernameLength + 1)) "x")
    Assert.Equal(Error InvalidCredentials, Auth.login [] "admin" "admin123")

[<Fact>]
let ``login accepts a password at the exact 128-character limit`` () =
    let maxPass = String('p', Constants.MaxPasswordLength)
    let maxUsers = [ Auth.createUser "maxuser" maxPass Viewer ]
    Assert.Equal(Viewer, (Auth.login maxUsers "maxuser" maxPass |> TestHelpers.ok).Role)
    Assert.Equal(Error InvalidCredentials, Auth.login maxUsers "maxuser" (maxPass + "x"))

let private averageMs (n: int) (f: unit -> unit) =
    f () // warm up
    let sw = Stopwatch.StartNew()
    for _ in 1..n do
        f ()
    sw.Elapsed.TotalMilliseconds / float n

[<Fact>]
let ``unknown usernames cost about as much time as wrong passwords`` () =
    let legacy = [ legacyUser "old" "oldpass" Viewer ]
    let known = averageMs 4 (fun () -> Auth.login users "admin" "wrong" |> ignore)
    let unknown = averageMs 4 (fun () -> Auth.login users "nobody" "wrong" |> ignore)
    let legacyWrong = averageMs 4 (fun () -> Auth.login legacy "old" "wrong" |> ignore)
    // Without the equaliser an unknown user returns in ~0 ms; allow generous slack for noisy machines.
    Assert.True(unknown > known * 0.5, sprintf "unknown=%.1fms known=%.1fms" unknown known)
    Assert.True(legacyWrong > known * 0.5, sprintf "legacy=%.1fms known=%.1fms" legacyWrong known)

// ---- N6: stored credential format checks ----

let private b64 (n: int) = Convert.ToBase64String(Array.zeroCreate<byte> n)
let private goodHash = "600000$" + b64 32
let private goodSalt = b64 16

[<Fact>]
let ``checkStored accepts what the application produces and legacy hashes`` () =
    let u = Auth.createUser "a" "pw" Admin
    Assert.Equal(Ok(), Auth.checkStored u.PasswordHash u.Salt)
    Assert.Equal(Ok(), Auth.checkStored (b64 32) goodSalt)            // legacy: bare Base64
    Assert.Equal(Ok(), Auth.checkStored ("100000$" + b64 32) (b64 8)) // smallest salt
    Assert.Equal(Ok(), Auth.checkStored goodHash (b64 64))            // largest salt
    Assert.Equal(Ok(), legacyUser "o" "pw" Viewer |> fun l -> Auth.checkStored l.PasswordHash l.Salt)

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("garbage")>]
[<InlineData("$")>]
[<InlineData("600000$")>]
[<InlineData("600000$AAAA")>]
[<InlineData("999$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("2000001$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("abc$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("-600000$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")>]
[<InlineData("600000$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=$x")>]
[<InlineData("600000$not base64!")>]
let ``checkStored rejects malformed password hashes`` (hash: string) =
    Assert.True(Result.isError (Auth.checkStored hash goodSalt))

[<Fact>]
let ``checkStored rejects wrong-size hashes and oversized text`` () =
    Assert.True(Result.isError (Auth.checkStored ("600000$" + b64 16) goodSalt))  // 16-byte hash
    Assert.True(Result.isError (Auth.checkStored ("600000$" + b64 64) goodSalt))  // 64-byte hash
    Assert.True(Result.isError (Auth.checkStored (String('A', 129)) goodSalt))
    Assert.True(Result.isError (Auth.checkStored null goodSalt))

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("###")>]
[<InlineData("AAAAAA==")>]   // 4 bytes: too short
[<InlineData("not-base64")>]
let ``checkStored rejects malformed salts`` (salt: string) =
    Assert.True(Result.isError (Auth.checkStored goodHash salt))

[<Fact>]
let ``checkStored rejects oversized salts`` () =
    Assert.True(Result.isError (Auth.checkStored goodHash (b64 65)))
    Assert.True(Result.isError (Auth.checkStored goodHash (String('A', 129))))
    Assert.True(Result.isError (Auth.checkStored goodHash null))

// ---- N7: the iteration count in a stored hash is parsed strictly ----

/// A hash that was REALLY computed with `iterations`, stored under the text `prefix` (which may be sloppy).
/// With the old lenient parser, " 600000$..." and "+600000$..." still verified.
let private hashStoredAs (prefix: string) (password: string) (salt: byte[]) (iterations: int) : string =
    let bytes = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32)
    prefix + "$" + Convert.ToBase64String bytes

let private userWith (hash: string) (salt: byte[]) : User =
    { Username = "u"; PasswordHash = hash; Salt = Convert.ToBase64String salt; Role = Viewer }

[<Theory>]
[<InlineData(1000)>]
[<InlineData(100000)>]
[<InlineData(250000)>]
[<InlineData(600000)>]
[<InlineData(2000000)>]
let ``plain integer iteration counts inside the allowed range verify, log in and pass the format check`` (iterations: int) =
    let salt = RandomNumberGenerator.GetBytes 16
    let user = userWith (hashStoredAs (string iterations) "pw" salt iterations) salt
    Assert.True(Auth.verifyPassword "pw" user.PasswordHash user.Salt)
    Assert.False(Auth.verifyPassword "other" user.PasswordHash user.Salt)
    Assert.Equal(Ok(), Auth.checkStored user.PasswordHash user.Salt)
    Assert.Equal(Viewer, (Auth.login [ user ] "u" "pw" |> TestHelpers.ok).Role)
    Assert.Equal(iterations < Auth.CurrentIterations, Auth.needsUpgrade user)

[<Theory>]
[<InlineData(" 600000")>]            // leading space
[<InlineData("600000 ")>]            // trailing space
[<InlineData("\t600000")>]           // tab
[<InlineData("600000\n")>]           // line break
[<InlineData("+600000")>]            // leading plus sign
[<InlineData("-600000")>]            // negative
[<InlineData("-0")>]
[<InlineData("6e5")>]                // exponent
[<InlineData("1E3")>]
[<InlineData("600,000")>]            // thousands separator
[<InlineData("600.000")>]
[<InlineData("600000.0")>]           // decimal point
[<InlineData("0x927C0")>]            // hexadecimal
[<InlineData("600_000")>]
[<InlineData("60 0000")>]            // inner space
[<InlineData("600000a")>]
[<InlineData("abc")>]
[<InlineData("")>]                   // nothing before the $
[<InlineData("٦٠٠٠٠٠")>] // Arabic-Indic digits
[<InlineData("６０００００")>] // full-width digits
[<InlineData("\u200F600000")>]       // hidden direction mark
[<InlineData("600000 ")>]       // no-break space
let ``sloppy iteration counts are rejected even when the hash was really computed with 600000`` (prefix: string) =
    let salt = RandomNumberGenerator.GetBytes 16
    let user = userWith (hashStoredAs prefix "pw" salt 600000) salt
    Assert.False(Auth.verifyPassword "pw" user.PasswordHash user.Salt, "verifyPassword")
    Assert.True(Result.isError (Auth.checkStored user.PasswordHash user.Salt), "checkStored")
    Assert.Equal(Error InvalidCredentials, Auth.login [ user ] "u" "pw")
    Assert.False(Auth.needsUpgrade user)

[<Theory>]
[<InlineData("0")>]
[<InlineData("1")>]
[<InlineData("999")>]                 // below the minimum
[<InlineData("2000001")>]             // above the maximum
[<InlineData("99999999")>]
[<InlineData("2147483647")>]
[<InlineData("2147483648")>]          // overflows Int32
[<InlineData("4294967296")>]
[<InlineData("99999999999")>]         // longer than any valid count
[<InlineData("999999999999999999999999")>]
let ``counts outside the allowed range or too large to be integers are rejected`` (prefix: string) =
    let salt = RandomNumberGenerator.GetBytes 16
    // hash bytes are irrelevant: it must be rejected before any expensive derivation happens
    let stored = prefix + "$" + Convert.ToBase64String(Array.zeroCreate<byte> 32)
    let sw = Stopwatch.StartNew()
    Assert.False(Auth.verifyPassword "pw" stored (Convert.ToBase64String salt))
    Assert.True(Result.isError (Auth.checkStored stored (Convert.ToBase64String salt)))
    Assert.True(sw.Elapsed < TimeSpan.FromSeconds 1.0)

[<Fact>]
let ``leading zeros are the same plain integer and are accepted`` () =
    // Documented behaviour: "0600000" is digits only and in range, so it means 600000.
    let salt = RandomNumberGenerator.GetBytes 16
    let user = userWith (hashStoredAs "0600000" "pw" salt 600000) salt
    Assert.True(Auth.verifyPassword "pw" user.PasswordHash user.Salt)
    Assert.Equal(Ok(), Auth.checkStored user.PasswordHash user.Salt)

[<Fact>]
let ``legitimate legacy hashes without a prefix still work exactly as before`` () =
    let u = legacyUser "old" "oldpass" Viewer
    Assert.DoesNotContain("$", u.PasswordHash)
    Assert.True(Auth.verifyPassword "oldpass" u.PasswordHash u.Salt)
    Assert.Equal(Ok(), Auth.checkStored u.PasswordHash u.Salt)
    Assert.True(Auth.needsUpgrade u)
    Assert.Equal(Viewer, (Auth.login [ u ] "old" "oldpass" |> TestHelpers.ok).Role)
    // and an explicit canonical legacy prefix is the same hash
    let salt = RandomNumberGenerator.GetBytes 16
    let explicit = userWith (hashStoredAs "100000" "pw" salt Auth.LegacyIterations) salt
    Assert.True(Auth.verifyPassword "pw" explicit.PasswordHash explicit.Salt)

[<Fact>]
let ``a hash that is only valid under a different iteration count does not verify`` () =
    // the count is part of the verification, so claiming a different count fails (no silent fallback)
    let salt = RandomNumberGenerator.GetBytes 16
    let user = userWith (hashStoredAs "500000" "pw" salt 600000) salt
    Assert.False(Auth.verifyPassword "pw" user.PasswordHash user.Salt)

[<Fact>]
let ``upgrade after login produces the canonical format`` () =
    let u = legacyUser "old" "oldpass" Viewer
    let up = Auth.upgradeHash u "oldpass"
    Assert.Matches("^600000\$[A-Za-z0-9+/]+=*$", up.PasswordHash)
    Assert.Equal(Ok(), Auth.checkStored up.PasswordHash up.Salt)

let private insertAt (index: int) (insertion: string) (s: string) =
    s.Substring(0, index) + insertion + s.Substring(index)

[<Theory>]
[<InlineData(" ")>]
[<InlineData("\t")>]
[<InlineData("\n")>]
[<InlineData("\r")>]
let ``whitespace inside stored hash Base64 is rejected`` (ws: string) =
    let u = Auth.createUser "a" "pw" Admin
    let prefix, hashB64 =
        match u.PasswordHash.Split('$') with
        | [| p; b |] -> p, b
        | _ -> failwith "unexpected hash format"
    let badPrefixed =
        [ prefix + "$" + ws + hashB64
          prefix + "$" + insertAt 4 ws hashB64
          prefix + "$" + hashB64 + ws ]
    for h in badPrefixed do
        Assert.False(Auth.verifyPassword "pw" h u.Salt, h)
        Assert.True(Result.isError (Auth.checkStored h u.Salt), h)
        Assert.Equal(Error InvalidCredentials, Auth.login [ { u with PasswordHash = h } ] "a" "pw")

    let leg = legacyUser "old" "pw" Viewer
    let badLegacy =
        [ ws + leg.PasswordHash
          insertAt 4 ws leg.PasswordHash
          leg.PasswordHash + ws ]
    for h in badLegacy do
        Assert.False(Auth.verifyPassword "pw" h leg.Salt, h)
        Assert.True(Result.isError (Auth.checkStored h leg.Salt), h)
        Assert.False(Auth.needsUpgrade { leg with PasswordHash = h })
        Assert.Equal(Error InvalidCredentials, Auth.login [ { leg with PasswordHash = h } ] "old" "pw")

[<Theory>]
[<InlineData(" ")>]
[<InlineData("\t")>]
[<InlineData("\n")>]
[<InlineData("\r")>]
let ``whitespace inside stored salt Base64 is rejected`` (ws: string) =
    let u = Auth.createUser "a" "pw" Admin
    let badSalts =
        [ ws + u.Salt
          insertAt 4 ws u.Salt
          u.Salt + ws ]
    for s in badSalts do
        Assert.False(Auth.verifyPassword "pw" u.PasswordHash s, s)
        Assert.True(Result.isError (Auth.checkStored u.PasswordHash s), s)
        Assert.Equal(Error InvalidCredentials, Auth.login [ { u with Salt = s } ] "a" "pw")
