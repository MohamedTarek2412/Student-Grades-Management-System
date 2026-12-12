# Data File Formats and Storage Layout

This document describes the JSON file schemas, validation rules, auxiliary files, and first-run storage rules implemented by the persistence layer:

- `src/StudentGrades.Data/Dtos.fs`
- `src/StudentGrades.Data/JsonRepository.fs`
- `src/StudentGrades.Data/Recovery.fs`
- `src/StudentGrades.Data/InstanceLock.fs`
- `src/StudentGrades.Data/Seed.fs`

---

## 1. Data Folder Location and Encoding

- **Default folder:** `%AppData%\StudentGrades` (`JsonRepository.defaultDirectory`).
- **Override:** `SGMS_DATA_DIR` environment variable, when set to a non-empty path.
- **Text encoding:** UTF-8 **without** a byte-order mark (`UTF8Encoding(false)`).
- **JSON formatting:** Indented JSON (`JsonSerializerOptions(WriteIndented = true)`).

Authentication data (`users.json`) and academic data (`students.json`) are always stored in separate files.

---

## 2. `students.json` Schema

Top-level JSON is a wrapper object (`StudentFile`) rather than a bare array so additional top-level fields can be introduced later without breaking existing files.

```json
{
  "Students": [
    {
      "Id": "S1001",
      "Name": "Amina Khalil",
      "Grades": [
        {
          "Course": "Mathematics",
          "Score": 92
        }
      ]
    },
    {
      "Id": "S1008",
      "Name": "Hassan Taha",
      "Grades": []
    }
  ]
}
```

### Fields

| Level | Field | JSON Type | Notes |
|---|---|---|---|
| Root (`StudentFile`) | `Students` | array of `StudentDto` | Required, must not be `null`. An empty array `[]` is valid. |
| `StudentDto` | `Id` | string | Required, trimmed on load, unique across all students (case-insensitive ordinal). |
| `StudentDto` | `Name` | string | Required, trimmed on load. |
| `StudentDto` | `Grades` | array of `GradeDto` | Optional when hand-edited (`null` or omitted defaults to `[]`). |
| `GradeDto` | `Course` | string | Required, trimmed on load, unique per student (case-insensitive ordinal). |
| `GradeDto` | `Score` | number (float) | Finite number in `0.0`..`100.0`; `-0.0` is normalized to `0.0`. |

---

## 3. `users.json` Schema

Top-level JSON is a wrapper object (`UserFile`). Passwords are never stored in plain text.

```json
{
  "Users": [
    {
      "Username": "admin",
      "PasswordHash": "600000$<base64-32-byte-hash>",
      "Salt": "<base64-salt>",
      "Role": "Admin"
    }
  ]
}
```

### Fields

| Level | Field | JSON Type | Notes |
|---|---|---|---|
| Root (`UserFile`) | `Users` | array of `UserDto` | Required, must not be `null`, and must contain at least one user. |
| `UserDto` | `Username` | string | Required, trimmed on load, unique across all users (case-insensitive ordinal). |
| `UserDto` | `PasswordHash` | string | PBKDF2-HMAC-SHA256 hash (`<iterations>$<Base64>` or legacy bare Base64). |
| `UserDto` | `Salt` | string | Strict Base64 salt (8 to 64 decoded bytes; new accounts use 16 bytes). |
| `UserDto` | `Role` | string | Must be exactly `"Admin"` or `"Viewer"`. |

---

## 4. Validation Rules on Load

`Dtos` reuses `StudentGrades.Core.Validation`, `Keys`, and `Auth.checkStored` on every record read from disk so hand-edited or partially damaged files cannot break domain invariants.

### Structural & Null-Safety Rules
- Top-level `null`, invalid JSON syntax, missing `Students`/`Users` property, or a wrong JSON type is rejected as `CorruptFile`.
- Any `null` element inside `Students`, `Grades`, or `Users` is checked before accessing fields and rejected as `CorruptFile`.
- Damaged files are **never** modified or overwritten on load.

### Text & Key Rules (`Validation`, `Types`, `Keys`)
- All text fields (`Id`, `Name`, `Course`, `Username`) must be non-blank after trimming and must not contain control characters, line/paragraph separators, or invisible Unicode format characters.
  - **Arabic-script exception:** in `Name` and `Course`, `U+200C` (ZWNJ) and `U+200D` (ZWJ) are permitted only when placed directly between two Arabic-script letters, tatweel, or diacritics.
- Maximum trimmed lengths:
  - `Id`: **20** characters (`Constants.MaxIdLength`)
  - `Name`: **100** characters (`Constants.MaxNameLength`)
  - `Course`: **60** characters (`Constants.MaxCourseLength`)
  - `Username`: **64** characters (`Constants.MaxUsernameLength`)
- Key uniqueness uses `Keys.comparer` (`StringComparer.OrdinalIgnoreCase`):
  - Duplicate student `Id` values in `students.json` -> rejected as `CorruptFile`.
  - Duplicate `Course` names within the same student -> rejected as `CorruptFile`.
  - Duplicate `Username` values in `users.json` -> rejected as `CorruptFile`.

### Score Rules
- `Score` must be finite (`not NaN`) and within `[0.0, 100.0]`.
- Negative zero (`-0`) is normalized to `0.0`.

### Credential Rules (`Auth.checkStored`)
- Both `PasswordHash` and `Salt` must be non-whitespace and at most **128** characters long.
- `PasswordHash` formats:
  - **Current:** `<iterations>$<Base64>`, where `<iterations>` is plain ASCII digits in `[1000, 2000000]` (new hashes use `600000`) and `<Base64>` decodes to **32** bytes.
  - **Legacy:** bare `<Base64>` (treated as `100000` iterations, **32** bytes); upgraded to `600000` iterations on next successful sign-in.
- Base64 strings in both `PasswordHash` and `Salt` are decoded strictly: any embedded or surrounding whitespace is rejected.
- `Salt` must decode to **8 to 64** bytes.
- An empty `Users` list (`[]`) is rejected (`"The file contains no user accounts, so nobody could sign in"`).

---

## 5. Auxiliary & Safety Files

All auxiliary files live alongside `students.json` and `users.json` in the data folder:

| File Pattern | Purpose | Lifecycle & Rules |
|---|---|---|
| `<file>.tmp` | Atomic write staging file | Created by `writeSafely`, written and flushed (`Flush(true)`), then swapped into `<file>`. Deleted on failure. Leftover `.tmp` files do not affect loading and do **not** count as prior installation evidence. |
| `<file>.bak` | Previous valid version of `<file>` | Created/updated from the second save onward via `File.Replace(tmp, path, path + ".bak")`. Never modified by recovery. If `<file>` is missing while `<file>.bak` exists, `loadOrSeed` returns `MissingWithBackup` instead of re-seeding. |
| `<file>.restore.tmp` | Backup restore staging file | Used by `Recovery.restoreFromBackup` when copying `<file>.bak` over `<file>`, then moved into place (or deleted on error). |
| `<file>.corrupt-<yyyyMMdd-HHmmss>` (or `-1`, `-2`, ...) | Preserved copy of a damaged file | Created before replacing a damaged `<file>` during user-confirmed backup restore (`File.Copy(..., false)` never overwrites existing preserved copies). Counts as prior installation evidence. |
| `app.lock` | Single-instance exclusive lock | Opened by `InstanceLock.tryAcquire` with `FileShare.None` and `FileOptions.DeleteOnClose`. Automatically released and removed by the OS when the process exits or crashes. Does **not** count as prior installation evidence. |

---

## 6. First-Run and Error Semantics (`loadOrSeed`)

1. **Directory / path conflicts and scan errors (`IoFailure`):**
   - If the data folder path itself is a file, if `users.json` or `students.json` is a directory, or if scanning the folder raises `IOException` or `UnauthorizedAccessException`, `loadOrSeed` returns `IoFailure`.
2. **Missing file with backup (`MissingWithBackup`):**
   - Checked before any seeding. If either `users.json` or `students.json` does not exist while its `.bak` file exists, `loadOrSeed` returns `MissingWithBackup` so the backup is preserved and offered for restore.
3. **Missing `users.json` on an existing installation (`UsersMissing`):**
   - If `users.json` is missing (without a `.bak`) and any installation trace exists (`students.json`, `students.json.bak`, `users.json.corrupt-*`, or `students.json.corrupt-*`), `loadOrSeed` returns `UsersMissing` and refuses to recreate default demo accounts.
4. **Fresh installation:**
   - Only when the folder is genuinely new (none of the traces above exist) are missing `users.json` / `students.json` created from `Seed.defaultUsers` and `Seed.sampleStudents`.