# Demo script

A guided walk-through (about 15-20 minutes) that shows the instructor every assignment requirement.
Each step says **what to do**, **what to say** and **what the instructor should see**.

## Where each requirement is shown

| Assignment requirement | Step |
|---|---|
| 1. Student database: ID, name, grades as F# Records/Lists | 3 (screen), 12 (code) |
| 1. Add / edit / remove students | 3 |
| 2. Individual averages | 4 |
| 2. Class-wide statistics and pass/fail rates | 5 |
| 2. Highest and lowest grades | 5 |
| 3. Roles: Admin full control, Viewer read-only | 2, 6 |
| 4. Functional GUI | the whole demo |
| 5. GitHub: 4+ contributors, 5 days before | 13 |
| Technical: persistence, validation, security, tests | 7-11 |

## 0. Prepare (before the instructor arrives)

1. Close the application. Use a clean demo folder so the numbers below match:
   ```
   $env:SGMS_DATA_DIR = "$env:TEMP\sgms-demo"
   Remove-Item $env:SGMS_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
   dotnet build
   ```
2. Start the application from the same PowerShell window: `dotnet run --project src/StudentGrades.App`.
3. Keep a second PowerShell window open in the project folder for the test run (step 11).

The first run creates 8 sample students and two accounts (`admin` / `admin123`, `viewer` / `viewer123`).

## 1. Introduction (1 min)

*Say:* "A Windows desktop application in F#. Three layers: Core holds all business logic and has no UI or file access; Data stores JSON files; App is the Windows Forms interface."

## 2. Viewer first: read-only access (requirement 3)

1. Sign in as `viewer` / `viewer123`.
2. Point out the grey badge **VIEWER - READ ONLY**.
3. **Dashboard** - show the cards. With the demo data you should see:

   | Card | Value |
   |---|---|
   | Total students | 8 (7 graded, 1 without grades) |
   | Passed / Failed | 5 / 2 |
   | Class average | 67.0 |
   | Pass rate / Fail rate | 71.4% / 28.6% |

4. **Students** - the table has **no Add / Edit / Delete buttons**; only *View details* and *Open grades*. Select a student and click *View details*.
5. **Grades** - the buttons *Add grade / Edit grade / Remove grade* are absent too.
6. **Reports** - open them (Viewer may read reports).
7. *Say:* "The buttons are hidden, but the real protection is in Core: every write operation checks the role first and returns *Unauthorized* for a Viewer. This is covered by tests."
8. Click **Sign out**.

## 3. Admin: student database (requirement 1)

Sign in as `admin` / `admin123` (blue badge **ADMIN - FULL ACCESS**).

**Add** (Students screen -> *Add student*):
1. Enter ID `S2001`, name `Demo Student` -> Save. The student appears; "Showing 9 of 9 students".
2. Try again with ID `s2001` -> the dialog stays open and shows *"A student with ID 's2001' already exists."* (IDs are case-insensitive). Cancel.
3. Try an empty name -> *"Student name cannot be empty."*. Cancel.
4. Try a 25-character ID -> *"Student ID cannot be longer than 20 characters."*. Cancel.
5. Optional: add a student with an Arabic name such as `أمينة خليل` - it is stored and shown correctly. Pasting a name or ID that hides an invisible character (a zero-width space or a direction mark) is refused with a clear message, while genuine Arabic text is never affected.

**Search:** type `amina` in the search box -> one row. Type `S100` -> eight rows. Clear it.

**Edit:** select `S2001` -> *Edit* -> change the name to `Demo Student Two` -> Save. Edit again and try to change the ID to `S1001` -> rejected as a duplicate.

**Remove:** select `S2001` -> *Delete* -> the confirmation says it cannot be undone; click *No* (nothing happens), then *Delete* again and *Yes*. The count drops back to 8.

*Say:* "Students are F# records holding a list of course grades. Each operation returns a new list - the old one is never changed."

## 4. Admin: grades and individual averages (requirement 2)

1. On the Students screen add a temporary student `S2002` / `Grade Demo` (it is deleted at the end of this step, so the sample data and the figures in step 5 stay unchanged). Select it -> *Open grades*. The result card shows *No grades*.
2. *Add grade*: course `Mathematics`, score `80` -> Save. Add `Physics` with `45,5` (a comma; both separators work) and `Programming` with `70`.
3. Show the cards: **Average 65.2** ((80 + 45.5 + 70) / 3 = 65.17, displayed with one decimal), **Result Passed**, **Courses 3**.
4. Edit `Physics` to `30` -> average becomes **60.0**, still Passed. Edit `Mathematics` to `20` -> average **40.0**, **Failed** (red).
5. Validation: *Add grade* with score `101` -> *"Score must be a number between 0 and 100."*; with `abc` -> *"Score must be a number, for example 87.5."*; a second `Mathematics` -> *"This student already has a grade for 'Mathematics'."*.
6. *Remove grade* for `Programming` (confirm) -> the average is recalculated from the remaining two grades.
7. Edge case to mention: an average of 49.96 is **displayed as 50.0 and counts as Passed** - the pass/fail decision uses the same rounded average that is shown, so screen and result never disagree.
   Another detail: add a score such as `87.456`; the table shows `87.46` but *Edit grade* is filled with the exact `87.456`, so saving without changes never alters a score.
8. Go back to the Students screen and **delete `S2002`** (confirm). The data is back to the original eight students.

## 5. Class statistics, pass/fail rates, highest and lowest grades (requirement 2)

Go to **Dashboard**, then **Reports**. With the original sample data (restored at the end of step 4) you should see: 

| Report item | Expected value with the original sample data |
|---|---|
| Highest grade | **100** - Nour Ibrahim, Programming |
| Lowest grade | **30** - Karim Saleh, Mathematics |
| Top performer | Nour Ibrahim, average 98.7 |
| Lowest performer | Karim Saleh, average 35.8 |
| Class average | 67.0 (mean of the 7 graded students' averages) |
| Pass rate / fail rate | 5 of 7 = 71.4% / 2 of 7 = 28.6% |

Open the ranking table: ranks 1-7 by average, the ungraded student last with "—" and "No grades".

*Say:* "The class average is the mean of the students' averages; students without grades are excluded from averages and rates. This definition is written in the README."

## 6. Roles recap (requirement 3)

*Say:* "Admin sees every button; the Viewer saw none of the editing controls." Optionally sign out and show once more that the Viewer cannot edit.

## 7. Persistence

1. Close the application with the window's X button.
2. Start it again and sign in as Admin: every change is still there.
3. Open the data folder (`$env:SGMS_DATA_DIR`) in Explorer: `students.json`, `users.json`, and `*.bak` files.
4. Open `users.json`: passwords are **not** readable - only a salted PBKDF2 hash (`"600000$..."`). Open `students.json`: student data only; accounts and student data are in separate files.

## 8. Security

- *Show:* sign in with a wrong password and with an unknown username - the **same** message appears for both (*"Invalid username or password."*), so usernames cannot be probed.
- *Say:* PBKDF2-SHA256 with 600,000 iterations and a random salt per user; older hashes still work and are upgraded automatically at the next login; unknown usernames cost the same time as wrong passwords.
- Input limits and control-character rejection (step 3) protect the data files.

## 9. Data safety and recovery

1. Close the application. In the data folder open `students.json`, delete the last few characters (so the JSON is broken) and save.
2. Start the application: a warning explains the file is damaged and offers to **restore the backup** (it shows the backup's date and record count). Choose *No* first - the application closes and the file is untouched. Start again and choose *Yes*.
3. Show that the damaged file was **kept** as `students.json.corrupt-<date-time>` and the data is back (the version before the last save).
4. *Variant (optional):* with at least two saves behind you, close the application and delete only `students.json` (keep the `.bak`). The next start does **not** create demo data over it; it offers to restore the backup instead. Entries such as `{ "Students": [ null ] }` or an invalid password hash in `users.json` are handled the same way (reported as damaged, restore offered).
5. *Say:* "The application never overwrites a damaged or missing file silently, never restores without asking, and always keeps the damaged copy for investigation."

## 10. One copy at a time

With the application running, start it a second time (same PowerShell window and `SGMS_DATA_DIR`): a message says it is already running. *Say:* "Two copies would overwrite each other's changes."

## 11. Automated tests

In the second PowerShell window:

```
dotnet test
```

Show the summary (430+ tests, 0 failed). Mention the main groups: validation and statistics (hand-verified numbers), role permissions, authentication and password hashing, JSON persistence and corrupt-file handling, backup recovery, and tests that open the real windows for Admin and Viewer.

## 12. Code tour (3 minutes)

Show these files in this order:
1. `src/StudentGrades.Core/Types.fs` - `Student`, `CourseGrade`, `User`, `Role` (F# records and discriminated unions).
2. `src/StudentGrades.Core/StudentOps.fs` - add/edit/remove with `Result`, role check, immutable list in -> new list out.
3. `src/StudentGrades.Core/Statistics.fs` - averages, class statistics, pass rate, highest/lowest, ranking.
4. `src/StudentGrades.Core/Authorization.fs` - the permission rules (pattern matching).
5. `src/StudentGrades.App/AppState.fs` - the only place where the UI calls Core; saves after every change.

## 13. GitHub (requirement 5)

Open the repository on GitHub and show: the **Insights -> Contributors** page (four or more contributors), the commit history with each member's commits and dates (at least five days before the discussion), merged pull requests with reviews, and the green CI check. See the README for the team workflow.

## Resetting after the demo

```
Remove-Item $env:SGMS_DATA_DIR -Recurse -Force
```
