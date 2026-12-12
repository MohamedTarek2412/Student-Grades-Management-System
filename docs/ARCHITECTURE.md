# Architecture

## 1. Goals

- Meet the assignment: student database, grade management, two roles, a desktop GUI, collaborative development.
- Keep it simple: F# on .NET 9, Windows Forms, JSON files, no third-party runtime dependencies.
- Keep business logic **pure and testable**, separate from the presentation and from file access.

## 2. Layers

```
+----------------------------------------------+
| App  (Windows Forms)                         |  screens, AppState (session), startup
+--------------------+-------------------------+
                     | uses            uses
+--------------------v----------+      |
| Data  (JSON, recovery, lock)  |      |
+--------------------+----------+      |
                     | uses            |
+--------------------v-----------------v-------+
| Core  (types + pure functions)               |  no UI, no file system
+----------------------------------------------+
```

Dependencies only point downwards. `Core` has no reference to `Data` or `App`; `Data` has none to `App`.

| Project | Files (in compile order) |
|---|---|
| `StudentGrades.Core` | `Types.fs`, `Validation.fs`, `Authorization.fs`, `StudentOps.fs`, `Statistics.fs`, `Auth.fs` |
| `StudentGrades.Data` | `Dtos.fs`, `Seed.fs`, `JsonRepository.fs`, `Recovery.fs`, `InstanceLock.fs` |
| `StudentGrades.App` | `AppState.fs`, `Format.fs`, `Startup.fs`, `Theme.fs`, `Dialogs.fs`, `LoginForm.fs`, `DashboardView.fs`, `StudentsView.fs`, `GradesView.fs`, `ReportsView.fs`, `MainForm.fs`, `Program.fs` |
| `StudentGrades.Tests` | xUnit tests for each layer and the real windows |

## 3. Data model (`Core/Types.fs`)

```fsharp
type Role = Admin | Viewer
type CourseGrade = { Course: string; Score: float }
type Student = { Id: string; Name: string; Grades: CourseGrade list }
type User = { Username: string; PasswordHash: string; Salt: string; Role: Role }
type Permission = ViewStudents | ViewReports | ManageStudents | ManageGrades
type AppError = Unauthorized | DuplicateId of string | NotFound of string | InvalidId | InvalidName
              | InvalidUsername | InvalidScore of float | InvalidCourse | DuplicateCourse of string
              | InvalidCredentials | FieldTooLong of field * maxLength | InvalidCharacters of field
              | InvalidNumber of text
```

All types are immutable records or discriminated unions. The student list is an F# `list`. Statistics results (`ClassStats`, `GradeEntry`) are records defined with the statistics code.

**One definition of "same key"** (`Keys.same`, `Keys.hasDuplicates`): case-insensitive ordinal comparison, used for student IDs, course names and usernames everywhere (Core, Data, App).

## 4. Business logic (Core)

All functions are pure; failures are `Result` values, never exceptions.

- **Validation** - IDs, names, courses and usernames: required, length limit, and no **hidden characters**; score range 0-100 (NaN and infinity rejected, `-0` normalised to `0`); `parseScore` reads typed text independent of the regional settings (`87.5` or `87,5`, Arabic-Indic digits; mixed separators, exponents and words are rejected; direction marks at the very start or end of the text are ignored).

  Hidden characters (checked on the raw input, before trimming) are: control characters, line and paragraph separators, and Unicode *format* characters (zero-width space, word joiner, byte-order mark, soft hyphen, LRM/RLM/ALM marks, bidi embeddings, overrides and isolates). **Arabic text is protected by design:** letters, diacritics, tatweel and Arabic-Indic digits are ordinary characters and are never affected; in **names and courses** a zero-width non-joiner / joiner (U+200C / U+200D) is allowed only when it sits directly between two Arabic-script letters or diacritics (it changes how the word is drawn, e.g. Persian "می‌خواهم"). It is rejected everywhere else - in IDs and usernames, in Latin text, at the start or end, next to spaces or digits, or twice in a row - because there it would only create look-alike values.

  | Field | Max length |
  |---|---|
  | Student ID | 20 |
  | Student name | 100 |
  | Course name | 60 |
  | Username (also checked when `users.json` is loaded) | 64 |
  | Password at login | 128 |

- **Authorization** - `can role permission`; Admin has every permission, Viewer only `ViewStudents` and `ViewReports`. `require` returns `Result<unit, Unauthorized>`.
- **StudentOps** - `addStudent`, `editStudent`, `removeStudent`, `addGrade`, `editGrade`, `removeGrade`, `tryFind`, `search`. Each mutating function takes the caller's **role first**, checks the permission, validates the input and returns a **new** list; the original list is never modified.
- **Statistics** - student average, `roundAverage`, `hasPassed`, class statistics, highest/lowest grade, top and lowest performer, ranking.
- **Auth** - hashing and login (section 6).

### Statistics definitions

| Item | Definition |
|---|---|
| Student average | mean of the student's scores; `None` if no grades |
| Rounded average | average rounded to 1 decimal, half away from zero (`Statistics.roundAverage`); rounding is done on a `decimal` so exact ties such as 49.95 are not mis-rounded by binary floating point |
| Passed | rounded average >= 50.0 (`Constants.PassMark`) |
| Class average | mean of the **graded** students' averages (each student counts equally) |
| Pass / fail rate | passed (failed) / graded students, in percent |
| Highest / lowest grade | extreme single score in the class, with student and course; first on ties |
| Top / lowest performer | graded student with the highest / lowest rounded average; the first one listed on ties |
| Ranking | by rounded average, ties share a rank (1, 2, 2, 4), ungraded last without a rank |

**Why the rounded average decides pass/fail.** The screens show one decimal. If the decision used the exact value, an average of 49.96 would be displayed as "50.0" yet marked Failed. Using the rounded value for the decision, the ranking and the display (all through `roundAverage`) makes them consistent by construction.

## 5. Application layer

`AppState` represents one signed-in session and is the single source of truth for the student list; controls only display it.

```
UI event -> AppState.AddStudent(...)
              -> StudentOps.addStudent role ...   (permission check + validation, pure)
              -> Repository.SaveStudents newList  (JSON file, safe write)
              -> on success: replace the in-memory list; UI reloads every screen
              -> on failure: the list is unchanged and the message is shown
```

- Errors become readable messages in `Messages` (App layer). Dialogs show validation errors **inside** the dialog and stay open.
- **Display text vs edit text** (`Format.score` / `Format.scoreExact`): tables and cards show scores with at most two decimals, but the edit dialog is filled with the exact stored value (the shortest text that reads back as the same number), so opening it and saving without changes can never alter a score.
- The UI asks `AppState.Can permission` (which asks Core) to decide which buttons to show. Even if a button were reachable, Core would still refuse the operation.
- `Startup` loads the data and runs the recovery flow; `Program` wires the single-instance lock, the sign-in/main-window loop and top-level error handling. Unexpected exceptions in event handlers show a message instead of closing the application.
- The mutable state that remains is small and local: the two fields inside `AppState` (list and selected student), and a few `ref` cells that connect closures in the UI (for example the sign-out flag). Everything in Core and Data is immutable.

### Screens

| Screen | Admin | Viewer |
|---|---|---|
| Sign in | yes | yes |
| Dashboard (6 statistic cards, class snapshot) | yes | yes |
| Students (search, details; add / edit / delete) | all | search and details only |
| Grades (per student; add / edit / remove) | all | view only |
| Reports (extremes, performers, class statistics, ranking) | yes | yes |

## 6. Security

- **Passwords** are never stored. `PasswordHash` is `"<iterations>$<Base64 PBKDF2-HMAC-SHA256 hash>"` with a 16-byte random salt per user and a 32-byte hash. Current work factor: **600,000** iterations. Comparison is constant-time.
- **Old hashes still work.** A hash without `$` was created by the first version (100,000 iterations) and is verified with that count. After a successful sign-in `Startup.upgradeAfterLogin` re-hashes the password with the current settings and saves it (a failed save never blocks the login).
- **Tampered files are safe.** The iteration count read from a file must be plain ASCII digits only (no whitespace, sign, separators, exponent, hexadecimal or non-ASCII numerals) and between 1,000 and 2,000,000, otherwise the hash is rejected - a modified `users.json` cannot make sign-in hang, and sloppy spellings such as `" 600000"` or `"+600000"` are not accepted. Leading zeros are digits, so `"0600000"` means 600000. Legacy hashes (bare Base64, no `$`) are verified with 100,000 iterations as before.
- **Authentication errors are uniform.** An unknown user, a wrong password, empty or oversized input all return the same `InvalidCredentials` after about the same amount of work (a dummy derivation for unknown users; extra padding for legacy hashes), so neither the message nor the timing reveals which usernames exist. A test enforces this.
- **Authorization** is checked in Core on every write, independent of the UI.
- **Input** is validated (length, hidden characters, ranges) before it can reach a file, and files are validated again when loaded (section 7).
- **Trust boundary.** The data files are local. Anyone who can edit `users.json` can change accounts; the application cannot defend against that.

## 7. Persistence (Data)

| File | Content |
|---|---|
| `students.json` | `{ "Students": [ { "Id", "Name", "Grades": [ { "Course", "Score" } ] } ] }` |
| `users.json` | `{ "Users": [ { "Username", "PasswordHash", "Salt", "Role" } ] }` |

Authentication data and student data are in **separate files**. The file format uses only primitives and arrays (`Dtos.fs`). When a file is loaded every record is validated again, with the same Core rules as for typed input:

- **students** - ID, name, course and score rules, duplicate IDs, duplicate courses per student;
- **users** - username rules, **password-hash and salt format** (`Auth.checkStored`: supported iteration count, 32-byte hash, 8-64 byte Base64 salt, length caps), role (exactly `Admin` or `Viewer`), duplicate usernames, and at least one account.

Anything that fails - including `null` entries, wrong JSON types and shapes the converters did not anticipate - is reported as `CorruptFile`; a damaged file never crashes the application and never loads partially.

- **Safe writes**: the new content is written to `<file>.tmp` and flushed to disk, then swapped in with `File.Replace`, which keeps the previous version as `<file>.bak`. The very first save of a file (nothing to replace) has no `.bak`; it appears from the second save onward. A failed write removes its temp file and leaves the existing file untouched.
- **First run**: a file that does not exist is created from seed data - **unless its `.bak` exists**. A missing file with a backup is reported as `MissingWithBackup`, nothing at all is created, and the recovery flow below is offered; otherwise the next save would have rotated the demo data into the `.bak` and destroyed the real backup. An existing file - including an intentionally empty student list - is never re-seeded.
- **The user database is never recreated for an existing installation.** `users.json` is created from seed data only when the data folder is genuinely new. If it is missing, has no `.bak`, and there are signs of an earlier installation (`students.json` or its backup, or a preserved `.corrupt-` copy of either file), `loadOrSeed` returns `UsersMissing` and creates nothing: recreating it would silently reinstate the demo accounts with their known passwords on a machine that holds real data. `Startup` stops with a message that explains this. The `app.lock` file (which exists before the first load) and leftover `.tmp` files are not evidence of an installation. If only `students.json` is missing (and has no backup), sample students are still created, because that can happen after a first run that was interrupted.
- **Damaged files are never overwritten.** Malformed JSON, the wrong shape, `null` entries, invalid values, duplicate IDs, an invalid password hash, an empty user list or a zero-byte file all give `CorruptFile` and the application refuses to start with that file.
- **Recovery** (`Recovery.fs`, driven by `Startup`):
  1. If `<file>.bak` exists **and passes the same validation**, the user is asked (default answer: *No*) whether to restore it, with the backup's date and record count. This applies to a damaged file *and* to a missing file whose backup exists.
  2. On *Yes*: a damaged file is **copied** to `<file>.corrupt-<date-time>` (never overwriting an earlier copy; a missing file has nothing to keep), then the backup is copied into place. The backup itself is left unchanged.
  3. On *No*, or when there is no usable backup (including a damaged backup): nothing is changed and the application explains why it cannot start.
- **Single instance**: `app.lock` is opened exclusively (delete-on-close) for the lifetime of the application. A second copy on the same data folder is refused; Windows releases the lock automatically if the process crashes.

## 8. Testing strategy

| Area | What is verified |
|---|---|
| Validation | limits at the boundary, control characters, score range, text parsing in several cultures |
| Authorization / StudentOps | role x permission matrix; every operation as Admin and Viewer; immutability |
| Statistics | hand-computed values; empty class, ungraded students, ties, pass-mark boundary and rounding |
| Auth | hash format, legacy compatibility and upgrade, strict iteration-count parsing (whitespace, signs, non-ASCII digits, range), tampered hashes, uniform errors and timing |
| Repository / Recovery | round trips (including Arabic text), missing/empty/corrupt files, `null` entries, invalid user records, failed saves, backup restore, preserved copies, missing file with backup, lock |
| AppState / Startup | Admin and Viewer workflows, failed saves keep state, recovery prompts, hash upgrade after login |
| Windows and dialogs | the real sign-in and main windows run off-screen: button visibility per role, grids, refresh, statistics; the real add/edit dialogs (exact score pre-fill in several cultures, hidden-character errors, Arabic names) |

Manual checks for the visual parts are in `MANUAL_TEST_CHECKLIST.md`.

## 9. Key decisions

| Decision | Reason |
|---|---|
| Windows Forms | built into .NET, no extra packages, simple to demonstrate |
| JSON files | local persistence without a database; human-readable for the demo |
| Functions over classes in Core | pure, easily tested code; immutable data |
| `Result` instead of exceptions | expected failures are part of the types; the UI shows messages |
| Authorization in Core, not in the UI | a UI mistake cannot grant write access |
| Hash string carries its iteration count | raise the cost later without breaking existing accounts |
| Round before deciding pass/fail | the screen and the result can never disagree |
| Never recreate `users.json` for an existing installation | a silent reset would reinstate known demo passwords; stopping with an explanation is safer |
| Never re-seed a file whose backup exists | creating demo data would let the next save destroy the only copy of the real data |
| Joiners allowed only between Arabic-script letters | keeps Persian/Arabic words correct without allowing invisible look-alike values |
| Edit dialog shows the exact stored score | opening and saving can never change a value |
| Per-course grades 0-100, pass mark 50 | assumptions of the project; the pass mark is one constant |

## 10. Known limitations

- Windows only; not DPI-aware.
- No user-management or password-change screens; two fixed demo accounts.
- Recovery restores only the single previous version (`.bak`).
- Losing `users.json` without a copy or backup makes the installation unable to start (by design); the only way out is a new data folder, which discards the student data too.
- No concurrent multi-user access (by design: one copy per data folder).
