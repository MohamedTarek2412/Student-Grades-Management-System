namespace StudentGrades.Core

open System
open System.Globalization
open System.Security.Cryptography

/// Salted PBKDF2-SHA256 password hashing and login. Plain-text passwords are never stored.
///
/// Stored format of `PasswordHash`:  "<iterations>$<base64 hash>"  (e.g. "600000$...").
/// Hashes without a "$" were written by the first version of the app (100,000 iterations) and
/// still verify; they are upgraded to the current cost the next time that user signs in.
module Auth =

    /// Current work factor (OWASP guidance for PBKDF2-HMAC-SHA256).
    [<Literal>]
    let CurrentIterations = 600_000

    /// Work factor of hashes written before iterations were stored.
    [<Literal>]
    let LegacyIterations = 100_000

    // A tampered file must not be able to demand billions of iterations.
    let private minAcceptedIterations = 1_000
    let private maxAcceptedIterations = 2_000_000
    let private hashSize = 32

    let private derive (password: string) (salt: byte[]) (iterations: int) : byte[] =
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, hashSize)

    /// The iteration count must be plain ASCII digits and nothing else: no whitespace, sign,
    /// thousands separator, decimal point, exponent or non-ASCII numerals. (Int32.Parse would have
    /// accepted " 600000" and "+600000".) Range is checked separately by `decode`.
    let private tryParseIterations (text: string) : int option =
        if text.Length = 0 || text.Length > 10 || not (text |> Seq.forall (fun c -> c >= '0' && c <= '9')) then
            None
        else
            match Int32.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture) with
            | true, value -> Some value
            | _ -> None

    /// Decodes Base64 strictly without ignoring embedded or surrounding whitespace.
    let private tryFromBase64Strict (text: string) : byte[] option =
        if isNull text || text.Length = 0 || (text |> Seq.exists Char.IsWhiteSpace) then
            None
        else
            try
                Some(Convert.FromBase64String text)
            with :? FormatException ->
                None

    /// (iterations, hash bytes) from a stored hash, or None if it is malformed or out of range.
    /// Two formats: "<iterations>$<Base64>" and the legacy bare Base64 (100,000 iterations).
    let private decode (stored: string) : (int * byte[]) option =
        let parsed =
            match stored with
            | null -> None
            | s when s.Contains '$' ->
                match s.Split('$') with
                | [| count; hashText |] -> tryParseIterations count |> Option.map (fun n -> n, hashText)
                | _ -> None
            | s -> Some(LegacyIterations, s)
        match parsed with
        | Some(iterations, hashText) when iterations >= minAcceptedIterations && iterations <= maxAcceptedIterations ->
            tryFromBase64Strict hashText |> Option.map (fun bytes -> iterations, bytes)
        | _ -> None

    /// Returns (stored hash, salt). The hash string carries its iteration count.
    let hashPassword (password: string) : string * string =
        let salt = RandomNumberGenerator.GetBytes 16
        let hash = derive password salt CurrentIterations
        sprintf "%d$%s" CurrentIterations (Convert.ToBase64String hash), Convert.ToBase64String salt

    let verifyPassword (password: string) (hash: string) (salt: string) : bool =
        match decode hash, tryFromBase64Strict salt with
        | Some(iterations, expected), Some saltBytes ->
            let actual = derive password saltBytes iterations
            CryptographicOperations.FixedTimeEquals(ReadOnlySpan expected, ReadOnlySpan actual)
        | _ -> false

    // Sizes of what hashPassword produces; stored text is also capped so a hand-edited file cannot
    // smuggle in huge strings.
    let private maxStoredText = 128
    let private minSaltBytes = 8
    let private maxSaltBytes = 64

    /// Checks that stored credentials could really have been produced by this application:
    /// "<iterations>$<Base64>" (or a legacy bare Base64 hash) with a supported iteration count and a
    /// 32-byte hash, plus a Base64 salt of 8-64 bytes. Used when users.json is loaded.
    let checkStored (hash: string) (salt: string) : Result<unit, string> =
        if String.IsNullOrWhiteSpace hash || hash.Length > maxStoredText then
            Error "the password hash is missing or too long"
        elif String.IsNullOrWhiteSpace salt || salt.Length > maxStoredText then
            Error "the salt is missing or too long"
        else
            match decode hash with
            | None -> Error "the password hash is not in a supported format"
            | Some(_, bytes) when bytes.Length <> hashSize -> Error(sprintf "the password hash must be %d bytes" hashSize)
            | Some _ ->
                match tryFromBase64Strict salt with
                | None -> Error "the salt is not valid Base64"
                | Some bytes when bytes.Length < minSaltBytes || bytes.Length > maxSaltBytes ->
                    Error(sprintf "the salt must be %d to %d bytes" minSaltBytes maxSaltBytes)
                | Some _ -> Ok()

    /// True when the stored hash uses fewer iterations than the current standard.
    let needsUpgrade (user: User) : bool =
        match decode user.PasswordHash with
        | Some(iterations, _) -> iterations < CurrentIterations
        | None -> false

    /// Re-hashes the (already verified) password with the current cost and a fresh salt.
    let upgradeHash (user: User) (password: string) : User =
        let hash, salt = hashPassword password
        { user with PasswordHash = hash; Salt = salt }

    let createUser (username: string) (password: string) (role: Role) : User =
        let hash, salt = hashPassword password
        { Username = username
          PasswordHash = hash
          Salt = salt
          Role = role }

    // Burns time so that failed logins cost the same whether or not the username exists.
    let private dummySalt = Array.zeroCreate<byte> 16
    let private burn (iterations: int) =
        if iterations > 0 then derive "timing-equaliser" dummySalt iterations |> ignore

    /// Unknown user, wrong password, missing or oversized input all return the same error after
    /// roughly the same amount of work, so neither the message nor the timing reveals which
    /// usernames exist.
    let login (users: User list) (username: string) (password: string) : Result<User, AppError> =
        let username = (match username with null -> "" | u -> u).Trim()
        let password = match password with null -> "" | p -> p
        let tooLong = username.Length > Constants.MaxUsernameLength || password.Length > Constants.MaxPasswordLength
        let found = if tooLong then None else users |> List.tryFind (fun u -> Keys.same u.Username username)
        match found with
        | Some u when verifyPassword password u.PasswordHash u.Salt -> Ok u
        | Some u ->
            // legacy hashes verify faster; pad up to the current cost
            match decode u.PasswordHash with
            | Some(iterations, _) -> burn (CurrentIterations - iterations)
            | None -> burn CurrentIterations
            Error InvalidCredentials
        | None ->
            burn CurrentIterations
            Error InvalidCredentials
