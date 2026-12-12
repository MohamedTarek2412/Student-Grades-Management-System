# Recovery and Startup Guide

This guide documents how **Student Grades Management System** starts up, locks its data folder, detects damaged or missing data files, and guides the user through backup recovery.

It reflects the implementation in:
- `src/StudentGrades.Data/Recovery.fs`
- `src/StudentGrades.Data/InstanceLock.fs`
- `src/StudentGrades.Data/JsonRepository.fs` (`loadOrSeed`, `writeSafely`)
- `src/StudentGrades.App/Startup.fs`
- `src/StudentGrades.App/Program.fs`
- `src/StudentGrades.App/AppState.fs` (`Messages.describeData`)

---

## 1. Core Safety Rules

1. **Never overwrite silently.** A damaged file or a missing file with a backup is never replaced automatically.
2. **Always ask first.** Every restore requires explicit user confirmation (*Yes*/*No*, with **No** as the default button).
3. **Always preserve evidence.** Before replacing a damaged file, the application copies it to `<file>.corrupt-<yyyyMMdd-HHmmss>` (adding `-1`, `-2`, ... if a file with that timestamp already exists) so earlier preserved copies are never overwritten.
4. **Never touch the backup.** Restoring copies `<file>.bak` into place via a temporary file (`<file>.restore.tmp`); `<file>.bak` itself remains untouched.
5. **Never reinstate demo accounts over an existing installation.** If `users.json` is missing and has no `.bak` while installation evidence exists, the application stops instead of recreating default credentials.
6. **One running instance per data folder.** `app.lock` prevents two windows from writing over each other's changes.

---

## 2. Data Folder and Files

By default, data is stored in `%AppData%\StudentGrades`. Setting the environment variable `SGMS_DATA_DIR` overrides this folder (useful for demos and testing).

| File | Purpose | Created / Updated When |
|---|---|---|
| `students.json` | Student records and course grades | First run (seed) and every student/grade save |
| `users.json` | User accounts (username, role, PBKDF2-SHA256 hash, salt) | First run (seed) and password-hash upgrade |
| `students.json.bak` / `users.json.bak` | Previous valid version of each file | From the **second** save onward via `File.Replace` |
| `*.tmp` | Staging file during a normal atomic write | Deleted on rename or failed write |
| `*.restore.tmp` | Staging file during a backup restore | Deleted on rename or failed restore |
| `*.corrupt-<yyyyMMdd-HHmmss>` | Preserved copy of a damaged file after user confirms restore | When restoring over an existing damaged file |
| `app.lock` | Exclusive lock file (`FileShare.None`, `DeleteOnClose`) | Held for the lifetime of the running application |

---

## 3. Startup Sequence

1. **`Program.main` resolves the data folder** (`SGMS_DATA_DIR` if non-empty, otherwise `%AppData%\StudentGrades`).
2. **Acquire single-instance lock (`InstanceLock.tryAcquire`)**:
   - Opens `app.lock` with `FileShare.None` and `FileOptions.DeleteOnClose`.
   - Fails immediately if another instance holds the lock or if the folder cannot be created/accessed.
3. **Load or seed data (`Startup.loadData` -> `JsonRepository.loadOrSeed`)**:
   - Checks whether either file is missing while its `.bak` exists (`MissingWithBackup`).
   - Checks whether `users.json` is missing without a `.bak` on an existing installation (`UsersMissing`).
   - Otherwise seeds missing files, loads and validates both files, and runs the recovery flow if any file is `CorruptFile` or `MissingWithBackup`.
4. **Run login & main window loop (`Program.runSessions`)**:
   - After a successful sign-in, `Startup.upgradeAfterLogin` upgrades legacy (100,000-iteration) password hashes to the current work factor (600,000 iterations) and saves `users.json` (a failed save does not block the sign-in).

---

## 4. Scenarios, Behavior, and Exact Messages

> **Note:** On any startup failure returned by `Startup.loadData`, `Program.fs` appends `\n\nThe application will close.` to the message and exits with code `1`.

### Scenario 1: Another copy is already running (`AlreadyRunning`)
- **Cause:** Another process holds an exclusive lock on `<data-dir>\app.lock`.
- **What the app does:** Refuses to start (exit code `1`), leaving the first instance and data files untouched.
- **Exact message (Information box):**
  > `Student Grades Management System is already running.`
  > `Close the other window first (two copies could overwrite each other's changes).`
- **What the user should do:** Switch to the already open window, or close it before launching a new copy (or use a different `SGMS_DATA_DIR`).
- **Crash recovery:** Because `app.lock` is an OS file lock with `FileOptions.DeleteOnClose`, Windows releases it automatically if the process crashes; stale locks cannot lock users out.

---

### Scenario 2: Data folder is unusable (`CannotCreate`)
- **Cause:** `Directory.CreateDirectory` or opening `app.lock` throws `IOException` (e.g., `SGMS_DATA_DIR` points to an existing file instead of a folder) or `UnauthorizedAccessException`.
- **What the app does:** Refuses to start (exit code `1`).
- **Exact message (Error box):**
  > `Cannot start: the data folder '<dir>' is not usable.`
  >
  > `<reason>`
- **What the user should do:** Fix folder permissions or point `SGMS_DATA_DIR` to a valid writable directory.

---

### Scenario 3: Brand-new data folder or healthy installation
- **Cause:** Either both `users.json` and `students.json` are valid, or the folder is genuinely new (no `users.json`, no `students.json`, no `.bak` files, and no `.corrupt-*` copies; `app.lock` and leftover `.tmp` files do not count as an existing installation).
- **What the app does:** Seeds demo accounts (`admin`/`admin123`, `viewer`/`viewer123`) and 8 sample students if missing, then opens the sign-in window with no prompts.

---

### Scenario 4: Damaged `students.json` or `users.json` with a valid `.bak`
- **Triggers:** Broken JSON, zero-byte file, `null` root or `null` array elements, invalid field values/lengths/characters, duplicate student IDs/courses/usernames, empty `{ "Users": [] }`, or invalid password hash/salt format.
- **What the app does:** `Recovery.findBackup` validates `<file>.bak` using the same rules as a normal load. If valid, asks the user with a Warning Yes/No dialog (title: `Student Grades Management System - data problem`, default button: **No**).
- **Exact confirmation prompt:**
  > `The data file '<path>' is corrupt or invalid: <reason>`
  >
  > `A backup from <yyyy-MM-dd HH:mm> with <N> record(s) is available.`
  >
  > `Restore it? The damaged file will be kept next to it as '<file>.corrupt-<date>'. Any changes made after the backup was taken will be lost.`
- **If the user chooses *Yes*:**
  1. Copies the damaged file to `<path>.corrupt-<yyyyMMdd-HHmmss>`.
  2. Copies `<path>.bak` to `<path>.restore.tmp` and moves it over `<path>` (`.bak` stays untouched).
  3. Shows an Information message:
     > `The backup was restored.`
     > `The damaged file was kept as:`
     > `<preserved-path>`
  4. Retries loading (up to `maxRestores = 2`, allowing both `users.json` and `students.json` to be restored one at a time in one startup).
- **If the user chooses *No*:**
  - Nothing on disk is modified; the application shows an Error dialog and closes:
    > `The data file '<path>' is corrupt or invalid: <reason>`
    >
    > `Nothing was changed.`
    >
    > `The application will close.`

---

### Scenario 5: Missing `students.json` or `users.json` with a valid `.bak`
- **Cause:** The main file was deleted or moved, while `<file>.bak` still exists (from a previous second+ save).
- **What the app does:** `JsonRepository.loadOrSeed` returns `MissingWithBackup` before seeding anything, so demo data never overwrites the real `.bak` on the next save. Asks the user (default button: **No**).
- **Exact confirmation prompt:**
  > `The data file '<path>' is missing, but a backup of it ('<file>.bak') exists, so it was not recreated automatically.`
  >
  > `The backup is from <yyyy-MM-dd HH:mm> and holds <N> record(s).`
  >
  > `Restore it as '<file>'? Nothing is deleted or overwritten. Changes made after the backup was taken will be missing.`
- **If the user chooses *Yes*:**
  1. Restores `<path>.bak` as `<path>` (no `.corrupt-*` file is created since nothing damaged existed).
  2. Shows an Information message:
     > `The backup was restored as '<file>'.`
  3. Retries loading and continues startup.
- **If the user chooses *No*:**
  - Nothing is created or changed; the application shows an Error dialog and closes:
    > `The data file '<path>' is missing, but a backup of it ('<file>.bak') exists, so it was not recreated automatically.`
    >
    > `Nothing was changed.`
    >
    > `The application will close.`

---

### Scenario 6: Damaged file with no usable backup
- **Cause:** Either `<file>.bak` does not exist (e.g., damaged before a second save), or `<file>.bak` itself fails validation or cannot be read.
- **What `Recovery.findBackup` returns as `<why>`:**
  - Missing `.bak`: `there is no backup (.bak) file`
  - Corrupt `.bak`: `the backup is damaged too (<reason>)`
  - I/O error reading `.bak`: `the backup cannot be read (<reason>)`
- **What the app does:** Does **not** prompt to restore, leaves all files untouched, and closes.
- **Exact error message:**
  > `The data file '<path>' is corrupt or invalid: <reason>`
  >
  > `No backup can be used: <why>.`
  > `Your files were not changed. Fix or delete the damaged file (keep a copy), then start the application again.`
  >
  > `The application will close.`
- **What the user should do:** Inspect/repair the damaged JSON file (or back it up elsewhere and delete it if starting fresh; for `users.json`, deleting it without deleting `students.json` will trigger Scenario 8 on next start).

---

### Scenario 7: Missing file with a damaged or unreadable `.bak`
- **Cause:** The main file is missing, `<file>.bak` exists, and `<file>.bak` is corrupt or unreadable.
- **What the app does:** Does **not** seed over the backup, leaves `<file>.bak` untouched, and closes.
- **Exact error message:**
  > `The data file '<path>' is missing, but a backup of it ('<file>.bak') exists, so it was not recreated automatically.`
  >
  > `No backup can be used: <why>.`
  > `Your files were not changed. Repair or move the backup '<file>.bak' (keep a copy), then start the application again. To start with new demo data, delete the backup as well.`
  >
  > `The application will close.`
- **What the user should do:** Repair `<file>.bak` (or move it aside and restore from an external copy). To start fresh with demo data, move/delete `<file>.bak` (and the rest of the folder if resetting `users.json` as well).

---

### Scenario 8: `users.json` missing with no `.bak` on an existing installation (`UsersMissing`)
- **Cause:** `users.json` and `users.json.bak` are both missing, while at least one sign of an earlier installation is present (`students.json`, `students.json.bak`, `users.json.corrupt-*`, or `students.json.corrupt-*`).
- **Why the app stops:** Recreating `users.json` would silently reinstate known demo passwords (`admin`/`admin123`, `viewer`/`viewer123`) on a machine holding real student data.
- **What the app does:** Creates or modifies nothing and closes.
- **Exact error message:**
  > `The user database '<path>' is missing, although other data of this installation exists. For security the default accounts were not recreated automatically.`
  >
  > `Your files were not changed.`
  >
  > `Restore 'users.json' from a copy (for example from a backup of the data folder). To start completely fresh, close the application and move or delete the whole data folder - note that this also removes the student data.`
  >
  > `The application will close.`
- **What the user should do:** Restore `users.json` from an external backup, or move/delete the entire data folder to start completely fresh.

---

### Scenario 9: Only `students.json` missing with no `.bak`
- **Cause:** `users.json` is intact (or brand new) and `students.json` + `students.json.bak` are absent (for example after an interrupted first run).
- **What the app does:** Recreates `students.json` from `Seed.sampleStudents` and starts normally.

---

### Scenario 10: I/O failure or restore loop guard (`IoFailure` / `maxRestores`)
- **I/O failure** (e.g., locked file, permission denied, or a directory named `students.json`):
  > `Could not read or write '<path>': <reason>`
  >
  > `The application will close.`
- **Loop guard (`maxRestores = 2`)**: `Startup.loadData` permits at most 2 restores per startup (one for `users.json`, one for `students.json`). If a restored file still triggers a data problem on the third attempt, `Startup` stops and reports the underlying problem (`Failed what`) rather than looping.

---

### Scenario 11: Unexpected runtime errors (`Program.fs`)
- **UI event handler exception (`Application.ThreadException`)**:
  > `An unexpected error occurred. Your saved data is not affected.`
  >
  > `<exception-message>`
- **Fatal startup exception (`Program.main` catch-all)**:
  > `The application could not start.`
  >
  > `<exception-message>`

---

## 5. Quick Verification Commands (PowerShell)

Use an isolated temporary folder via `SGMS_DATA_DIR` so your normal `%AppData%\StudentGrades` folder is not touched:

```powershell
$env:SGMS_DATA_DIR = "$env:TEMP\sgms-recovery-test"
Remove-Item $env:SGMS_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue

# Run the app once to seed, then sign in as admin and make 2 saves so .bak files exist
dotnet run --project src/StudentGrades.App
```

Then close the app and test scenarios in `$env:SGMS_DATA_DIR`:
- **Damaged `students.json`:** truncate `students.json` -> start app -> verify *No* leaves everything unchanged -> start again -> verify *Yes* restores `.bak` and creates `students.json.corrupt-*`.
- **Missing `students.json` with `.bak`:** delete `students.json` -> start app -> verify restore prompt appears and `.bak` is not overwritten by demo data.
- **Users missing without `.bak`:** delete `users.json` and `users.json.bak` while `students.json` exists -> start app -> verify it stops with the `UsersMissing` error and creates no `users.json`.
- **Single-instance lock:** start one copy, keep it open, and run `dotnet run --project src/StudentGrades.App` in a second PowerShell window using the same `SGMS_DATA_DIR` -> verify the *"already running"* dialog appears.
- **Automated tests for this area:**
  ```powershell
  dotnet test --filter "FullyQualifiedName~RecoveryTests|FullyQualifiedName~InstanceLockTests|FullyQualifiedName~StartupTests"
  ```
