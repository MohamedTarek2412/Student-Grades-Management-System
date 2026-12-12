# Manual test checklist

Automated tests cover the logic, persistence, security and the main windows. This checklist covers what needs human eyes.
Tick each box (`[x]`) and note the date and tester at the bottom.

**Setup for every run** (clean data, so expected numbers match):

```
$env:SGMS_DATA_DIR = "$env:TEMP\sgms-manual"
Remove-Item $env:SGMS_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
dotnet run --project src/StudentGrades.App
```

## A. Sign in

| # | Action | Expected | OK |
|---|---|---|---|
| A1 | Sign in `admin` / `admin123` | Main window opens, badge "ADMIN - FULL ACCESS" | [ ] |
| A2 | Sign in `viewer` / `viewer123` | Main window opens, badge "VIEWER - READ ONLY" | [ ] |
| A3 | Wrong password | "Invalid username or password.", password box cleared | [ ] |
| A4 | Unknown username | Same message as A3 | [ ] |
| A5 | Empty username or password | "Enter your username and password." | [ ] |
| A6 | Username in capitals (`ADMIN`) | Signs in | [ ] |
| A7 | Press Enter in the password box | Same as clicking Sign in | [ ] |
| A8 | Close the sign-in window | Application exits | [ ] |
| A9 | Main window: *Sign out* | Returns to sign-in; changes made are kept after signing in again | [ ] |
| A10 | Main window: close with X | Application exits | [ ] |

## B. Dashboard (both roles)

| # | Expected with the original demo data | OK |
|---|---|---|
| B1 | Total students 8 ("7 graded, 1 without grades") | [ ] |
| B2 | Passed 5, Failed 2 | [ ] |
| B3 | Class average 67.0 | [ ] |
| B4 | Pass rate 71.4%, fail rate 28.6% | [ ] |
| B5 | Snapshot: highest 100 Nour Ibrahim - Programming; lowest 30 Karim Saleh - Mathematics; top performer Nour Ibrahim (98.7) | [ ] |
| B6 | Cards and text are not cut off at the minimum window size (resize to the smallest) | [ ] |

## C. Students (Admin)

| # | Action | Expected | OK |
|---|---|---|---|
| C1 | Add `S2001` / `Test One` | Appears in the list; counter "Showing 9 of 9" | [ ] |
| C2 | Add `s2001` again | Dialog stays open: "A student with ID 's2001' already exists." | [ ] |
| C3 | Add with empty name | "Student name cannot be empty." | [ ] |
| C4 | Add with empty ID | "Student ID cannot be empty." | [ ] |
| C5 | Add with a 21-character ID | "Student ID cannot be longer than 20 characters." | [ ] |
| C6 | Add with a 101-character name | "Student name cannot be longer than 100 characters." | [ ] |
| C7 | Cancel on the add dialog | Nothing added | [ ] |
| C8 | Edit `S2001`: change name | Updated in the list | [ ] |
| C9 | Edit `S2001`: change ID to `S2002` | Updated; still selected | [ ] |
| C10 | Edit `S2002`: set ID to `S1001` | Rejected as duplicate | [ ] |
| C11 | Delete -> *No* | Student remains | [ ] |
| C12 | Delete -> *Yes* | Student removed; counter decreases | [ ] |
| C13 | Search `amina` | One row | [ ] |
| C14 | Search `s100` (lower case) | Eight rows | [ ] |
| C15 | Search `zzz` | Empty list, "Showing 0 of N" | [ ] |
| C16 | *View details* (and double-click a row) | Dialog with name, ID, average, result, grades | [ ] |
| C17 | *Open grades* | Grades screen shows the same student | [ ] |
| C18 | No row selected | Edit, Delete, View details and Open grades are greyed out | [ ] |
| C19 | Add a student whose name is Arabic, e.g. `أمينة خليل` (type it on an Arabic keyboard, or paste it with `Set-Clipboard (-join ([char[]](0x623,0x645,0x64A,0x646,0x629,0x20,0x62E,0x644,0x64A,0x644)))`) | Saved and shown correctly; still correct after restarting | [ ] |
| C20 | Add an ID containing Arabic-Indic digits, e.g. `س-١٠٠١` | Accepted | [ ] |
| C21 | Paste an ID with a hidden zero-width space: in PowerShell run `Set-Clipboard ("S" + [char]0x200B + "9")`, then paste it into the ID box | Dialog stays open: "Student ID cannot contain control characters, line breaks or invisible formatting characters ..." | [ ] |
| C22 | Paste a name that starts with a right-to-left mark: `Set-Clipboard ([string][char]0x200F + "Test")` | Same kind of message for the name | [ ] |
| C23 | Persian word with a half-space (zero-width non-joiner) between two Arabic letters, used as a name: `Set-Clipboard (-join ([char[]](0x645,0x6CC,0x200C,0x62E,0x648,0x627,0x647,0x645)))` and paste | Accepted and shown intact (the joiner sits between two Arabic letters) | [ ] |
| C24 | The same joiner next to a space: `Set-Clipboard (-join ([char[]](0x645,0x200C,0x20,0x645)))`, or at the start of the name | Rejected with the hidden-characters message | [ ] |

## D. Grades (Admin)

| # | Action | Expected | OK |
|---|---|---|---|
| D1 | Select a student without grades | "No grades", hint text, average "-" | [ ] |
| D2 | Add `Mathematics` = `80` | Row added; average 80.0; Passed | [ ] |
| D3 | Add `Physics` = `45,5` (comma) | Accepted as 45.5 | [ ] |
| D4 | Add `Art` = `45.5` (point) | Accepted as 45.5 | [ ] |
| D5 | Score `abc` | "Score must be a number, for example 87.5." | [ ] |
| D6 | Score `101` and `-1` | "Score must be a number between 0 and 100." | [ ] |
| D7 | Score `1,234.5` | Rejected as not a number | [ ] |
| D8 | Duplicate course (`mathematics`) | "This student already has a grade for 'mathematics'." | [ ] |
| D9 | Empty course name | "Course name cannot be empty." | [ ] |
| D10 | Edit a grade (course name is read-only) | Score updated, average recalculated | [ ] |
| D11 | Remove a grade -> *No* / *Yes* | Kept / removed, average recalculated | [ ] |
| D12 | Average exactly on the pass mark (one grade `50`) | 50.0, Passed | [ ] |
| D13 | One grade `49.96` | Displayed 50.0, Passed; `49.94` -> 49.9, Failed | [ ] |
| D14 | Result colours | Passed green, Failed red, No grades grey | [ ] |
| D15 | Switch student with the drop-down | Cards and table update | [ ] |
| D16 | No row selected | Edit grade and Remove grade greyed out | [ ] |
| D17 | Add a grade with score `87.456`. The table shows `87.46`. Select it -> *Edit grade* | The score box shows the exact `87.456` (with a decimal comma on a German system). Press Save without changing it, then open Edit again: still `87.456` | [ ] |
| D18 | Add a grade with score `-0` | Stored and shown as `0` (never `-0`) | [ ] |
| D19 | Paste a score with a hidden direction mark: `Set-Clipboard ([string][char]0x200F + "87")` | Accepted as 87 | [ ] |
| D20 | Score with a hidden zero-width space inside: `Set-Clipboard ("8" + [char]0x200B + "7")` | "Score must be a number..." | [ ] |

## E. Reports (both roles)

| # | Expected with the original demo data | OK |
|---|---|---|
| E1 | Highest grade 100 (Nour Ibrahim - Programming); lowest 30 (Karim Saleh - Mathematics) | [ ] |
| E2 | Top performer Nour Ibrahim 98.7; lowest performer Karim Saleh 35.8 | [ ] |
| E3 | Class statistics table matches the dashboard | [ ] |
| E4 | Ranking: 1-7 by average, the ungraded student last with "-" | [ ] |
| E5 | After adding grades as Admin, the reports update on the next visit | [ ] |

## F. Viewer restrictions

| # | Action | Expected | OK |
|---|---|---|---|
| F1 | Students screen | No Add student / Edit / Delete buttons | [ ] |
| F2 | Students screen | *View details*, *Open grades* and search work | [ ] |
| F3 | Grades screen | No Add / Edit / Remove grade buttons | [ ] |
| F4 | Double-click, Delete key, Enter on the lists | Nothing can be changed | [ ] |
| F5 | Dashboard and Reports | Fully readable | [ ] |

## G. Persistence and data safety

| # | Action | Expected | OK |
|---|---|---|---|
| G1 | Make changes as Admin, close, restart | Changes are still there | [ ] |
| G2 | Open `users.json` | No readable password; hashes start with `600000$` | [ ] |
| G3 | Open `students.json` | Student data only | [ ] |
| G4 | After two saves | `students.json.bak` exists | [ ] |
| G5 | Break `students.json` (delete the last characters), start the app, answer *No* | App closes; file unchanged; no `.corrupt` file | [ ] |
| G6 | Same, answer *Yes* | Backup restored; `students.json.corrupt-<date>` kept with the damaged content | [ ] |
| G7 | Delete `students.json.bak`, break `students.json`, start | Message "No backup can be used"; file untouched; no restore question | [ ] |
| G8 | Replace `users.json` with `{ "Users": [] }` (with a `.bak` present) | Restore offered ("no user accounts") | [ ] |
| G9 | Make `users.json` empty (0 bytes) | Reported as damaged; never replaced silently | [ ] |
| G10 | After at least two saves, close the app and delete **only** `students.json` (keep `students.json.bak`), then start | A warning says the file is missing but its backup exists and asks to restore. Answer *No*: the app closes, nothing was created and the `.bak` is unchanged. Start again, answer *Yes*: the backup is restored (no `.corrupt` file, there was nothing damaged), the app starts, and `students.json.bak` is unchanged | [ ] |
| G10b | Close the app and delete the **whole** data folder (including the `.bak` files), then start | A fresh sample list and demo accounts are created, no questions asked | [ ] |
| G10c | Start the app with `SGMS_DATA_DIR` pointing to a folder that does not exist yet, then to an empty folder | Both initialise normally; `admin` / `admin123` and `viewer` / `viewer123` sign in | [ ] |
| G11 | Start a second copy while the first runs | "already running" message; first copy unaffected | [ ] |
| G12 | Close the first copy, start again | Starts normally | [ ] |
| G13 | Old account hash (first-version format). With the app closed, create an old-style `users.json` in the data folder using the snippet below, then start and sign in as `legacy` / `legacy-pass` | Signs in as Admin. Afterwards `users.json` shows `"PasswordHash": "600000$..."` for `legacy`; signing in again still works. A wrong password never changes the file | [ ] |
| G14 | Delete `users.json` (keep `users.json.bak`, which exists after the G13 upgrade) and start | Same restore prompt as G10, but for `users.json`; the default `admin` / `admin123` account is **not** recreated | [ ] |
| G14b | Take a folder that has been started once (so `students.json` exists), delete **only** `users.json` and make sure there is no `users.json.bak`, then start | The app stops with a message that the user database `users.json` is missing and that the default accounts were not recreated; no question is asked; **no `users.json` is created**; `students.json` is unchanged. Starting again gives the same result | [ ] |
| G14c | After G14b put a copy of the old `users.json` back | The app starts normally | [ ] |
| G15 | Close the app, give `students.json.bak` a good copy (save twice first), then replace `students.json` with `{ "Students": [ null ] }` and start | Reported as damaged ("...entry is null") and the restore question is offered; on *Yes* the damaged file is kept as `students.json.corrupt-<date>` | [ ] |
| G16 | Edit the `PasswordHash` of an account in `users.json` to `abc` (with a `.bak` present) and start | Reported as damaged (invalid password hash) and the restore question is offered; the app never starts with it | [ ] |
| G17 | Put a line break or a very long text (>64 chars) in a `Username` in `users.json` | Reported as damaged; never a crash | [ ] |

## H. General

| # | Check | OK |
|---|---|---|
| H1 | Window resizes without overlapping controls (minimum 1080 x 680) | [ ] |
| H2 | Tab key moves through the dialog fields in a sensible order | [ ] |
| H3 | Enter saves a dialog; Escape cancels it | [ ] |
| H4 | Names with Arabic or accented letters display correctly and survive a restart | [ ] |
| H5 | Windows regional setting with a decimal comma (e.g. German): scores `87,5` and `87.5` both work and are displayed with the local separator | [ ] |
| H6 | No error message boxes appear during normal use | [ ] |

## Creating an old-format (first version) `users.json` for test G13

Close the application, make sure `SGMS_DATA_DIR` points to the data folder you are testing, then run this in PowerShell (Windows PowerShell 5.1 or PowerShell 7). It writes one account, `legacy` / `legacy-pass`, hashed the way the first version did (100,000 iterations, no iteration count stored):

```powershell
$salt = New-Object byte[] 16
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($salt)
$kdf = New-Object System.Security.Cryptography.Rfc2898DeriveBytes("legacy-pass", $salt, 100000, [System.Security.Cryptography.HashAlgorithmName]::SHA256)
$hash = [Convert]::ToBase64String($kdf.GetBytes(32))
@{ Users = @(@{ Username = "legacy"; PasswordHash = $hash; Salt = [Convert]::ToBase64String($salt); Role = "Admin" }) } |
    ConvertTo-Json -Depth 4 | Set-Content "$env:SGMS_DATA_DIR\users.json" -Encoding UTF8
```

(If a `users.json` already exists it is replaced - use a clean test folder.) The hash in the file has no `$` before the Base64 text; after signing in as `legacy` it starts with `600000$`.

Tested by: ____________________  Date: ______________  Build / commit: ______________
