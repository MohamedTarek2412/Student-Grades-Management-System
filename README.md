# Student Grades Management System

A desktop application for managing students and their grades, written in **F#** for a university project.
Administrators maintain the student database and grades; viewers have read-only access to students, grades and reports.

## Features

- **Student database** - store student ID, name and grades; add, edit, remove, search (by ID or name) and view details.
- **Grade management** - per-course grades (0-100) with add, edit and remove; individual averages and Pass/Fail result.
- **Class statistics** - class average, passed/failed counts, pass and fail rates, highest and lowest grade (with student and course), top and lowest performer, full ranking.
- **User roles** - **Admin** has full control; **Viewer** is read-only. Enforced in the business logic, not only in the UI.
- **Desktop GUI** - Windows Forms: login, dashboard with statistic cards, students, grades and reports screens.
- **Local persistent storage** - JSON files with safe writes, an automatic backup, and a guided recovery when a data file is damaged or missing (always with your confirmation, never silently).
- **Security** - passwords stored only as salted PBKDF2-SHA256 hashes; strict input validation (limits, hidden characters) when typing and when loading files; one running copy per data folder.
- **Arabic-friendly** - Arabic (and Persian) names, courses and digits work; invisible formatting characters are rejected.
- **Automated tests** - 400+ xUnit tests (logic, persistence, recovery, security, and the real windows and dialogs).

## Technology stack

| Area | Choice |
|---|---|
| Language | F# |
| Runtime | .NET 9 |
| GUI | Windows Forms (built in, no extra packages) |
| Storage | JSON via `System.Text.Json` (built in) |
| Password hashing | PBKDF2-HMAC-SHA256 via `System.Security.Cryptography` (built in) |
| Tests | xUnit |
| CI | GitHub Actions (`.github/workflows/ci.yml`) |

The only NuGet packages are the test tools (xUnit, test SDK, coverlet) and `FSharp.Core`, which every F# project references implicitly. The application has no other third-party dependencies.

## Prerequisites

- **Windows 10 (1809) or Windows 11.** The GUI uses Windows Forms, so the application runs on Windows only.
- **.NET 9 SDK** (9.0.x). Download it from <https://dotnet.microsoft.com/download/dotnet/9.0> and check the installation:
  ```
  dotnet --version
  ```
  The output must start with `9.`.
- **Git**, to clone the repository.

## Installation and running

```
git clone https://github.com/MohamedTarek2412/Student-Grades-Management-System
cd Student-Grades-Management-System
dotnet build
dotnet run --project src/StudentGrades.App
```

Optional: set the environment variable `SGMS_DATA_DIR` to a folder to keep the data somewhere else (useful for demos and tests). PowerShell example:

```
$env:SGMS_DATA_DIR = "$env:TEMP\sgms-demo"
dotnet run --project src/StudentGrades.App
```

### Demo credentials

On the first run the application creates two demo accounts and eight sample students.

| Role | Username | Password | Can do |
|---|---|---|---|
| Admin | `admin` | `admin123` | everything: manage students and grades, see all reports |
| Viewer | `viewer` | `viewer123` | view students, grades, dashboard and reports only |

These are **demo** credentials for the university project, created only on the very first start of a new data folder. There is no password-change screen; the application stores only hashes.

### Where the data is stored

`%AppData%\StudentGrades\` (or `SGMS_DATA_DIR`):

| File | Content |
|---|---|
| `students.json` | students and grades |
| `users.json` | accounts (username, role, salted password hash) - kept separate from student data |
| `*.bak` | the previous version of a file. It is created when a save replaces an existing file, so a file has a `.bak` only from its **second** save onward |
| `*.corrupt-<date-time>` | a damaged file preserved during a restore from the backup (never deleted by the app) |
| `app.lock` | present only while the application is running |

To start again with fresh demo data, close the application and delete the **whole** data folder, including the `.bak` files. (If you delete only `students.json` or `users.json` while its `.bak` still exists, the application will not create anything over it; it offers to restore the backup instead. If you delete only `users.json` and there is no `.bak`, it refuses to start - see *Recovery* below.)

### Recovery

At startup the application never replaces a damaged or missing data file on its own:

- **A data file is damaged** (broken JSON, an entry that is `null`, a wrong value, an invalid password hash, ...) **or missing while its `.bak` exists** -> if the backup is valid, a warning shows its date and record count and asks whether to restore it (the default answer is *No*). On *Yes*, a damaged file is first copied to `<file>.corrupt-<date-time>`, then the backup is put in place; the backup itself is left untouched.
- **No usable backup** -> nothing is changed, and the message explains what to do.
- **`users.json` is missing and has no backup**, while the rest of an existing installation is there -> the application **stops** and explains that the user database is missing. It never recreates `users.json` (and so never brings back the demo accounts and their known passwords) on its own. Restore the file from a copy of your data folder; to start completely fresh, move or delete the whole data folder (this also removes the student data).
- The **demo accounts** are created **only when the data folder is genuinely new** (no `users.json`, no `students.json`, no backups and no preserved damaged copies). The `app.lock` file and leftover `.tmp` files do not count as an earlier installation. The **sample students** are created in a new folder too, and also if only `students.json` is missing and has no backup (for example after an interrupted first start); the student file is not protected the way the user database is.
- Changes made after the backup was taken are lost when it is restored.

## Architecture

Three layers with one-way dependencies, plus tests:

```
App (Windows Forms)  -->  Data (JSON, recovery)  -->  Core (types + pure logic)
        |_______________________________________________^
```

| Project | Responsibility |
|---|---|
| `src/StudentGrades.Core` | Records and unions, validation, authorization, student/grade operations, statistics, authentication. No UI and no file access. |
| `src/StudentGrades.Data` | JSON repository, seed data, backup recovery, single-instance lock. Depends on Core only. |
| `src/StudentGrades.App` | Windows Forms screens and `AppState` (the signed-in session). Contains no business rules. |
| `tests/StudentGrades.Tests` | xUnit tests for all three layers. |

Business rules live in Core; every change goes through `AppState`, which checks the role, validates, saves and only then updates the in-memory list. See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the full design.

### Definitions used by the statistics

- **Student average** - the mean of the student's course scores.
- **Displayed average** - the average rounded to **one decimal place** (half away from zero; an exact tie such as 49.95 always becomes 50.0, whatever the computer's binary representation of it). The same rounded number is used for the Pass/Fail decision, the ranking and the screen, so what you see always agrees with the result.
- **Pass mark** - a student **passes** when the displayed average is **50.0 or higher** (e.g. an average of 49.96 is shown as 50.0 and passes; 49.94 is shown as 49.9 and fails).
- **Class average** - the **mean of the averages of all graded students**. Each graded student counts equally, whatever number of courses they have. Students without any grades are excluded.
- **Pass rate / Fail rate** - passed (or failed) students divided by **graded** students, as a percentage.
- **Highest / lowest grade** - the single highest/lowest course score in the class (first one on ties), shown with student and course.
- **Top / lowest performer** - the graded student with the highest / lowest displayed average (the first one listed when averages tie).
- **Ranking** - by displayed average, best first; equal averages share a rank (1, 2, 2, 4); students without grades are listed last without a rank.

### Input rules

| Field | Rule |
|---|---|
| Student ID | required, at most 20 characters, unique (case-insensitive), no hidden characters (see below) |
| Student name | required, at most 100 characters, no hidden characters |
| Course name | required, at most 60 characters, no hidden characters, unique per student (case-insensitive) |
| Username | required, at most 64 characters, no hidden characters (also checked when `users.json` is loaded, together with the password-hash and salt format) |
| Score | a number from 0 to 100; `87.5` and `87,5` are both accepted whatever the Windows regional settings; Arabic-Indic digits are accepted; `-0` is stored as `0`; direction marks pasted around the number are ignored |

**Hidden characters** are rejected in IDs, names, courses and usernames: control characters and line breaks, line/paragraph separators, and invisible Unicode formatting characters (zero-width space, word joiner, byte-order mark, soft hyphen, left-to-right / right-to-left / Arabic letter marks, bidirectional overrides and isolates). Genuine Arabic text is not affected: letters, diacritics, tatweel and Arabic-Indic digits are all accepted, and in **names and courses** a zero-width (non-)joiner is accepted when it sits directly between two Arabic-script letters (as in Persian words such as "می‌خواهم"). A pasted value that fails shows a message in the dialog; remove the invisible character and try again.

## Testing

```
dotnet test
```

Runs every test (about 10 seconds). Tests that open Windows Forms windows run off-screen. Coverage, by area:

- **Core** - validation (limits, control characters, score parsing), authorization matrix, student and grade operations, statistics (hand-verified values, edge cases, rounding).
- **Security** - password hashing, legacy-hash compatibility and upgrade, unknown-user timing, tampered hashes, login behaviour, Viewer restrictions.
- **Data** - save/load round trips, missing, empty and corrupt files, failed saves, backup recovery, instance lock.
- **Application** - `AppState` workflows for both roles, startup and recovery prompts, and the real sign-in and main windows driven for Admin and Viewer.

A manual walk-through for the parts that need human eyes is in [docs/MANUAL_TEST_CHECKLIST.md](docs/MANUAL_TEST_CHECKLIST.md).

## Documentation

- [docs/DEMO_SCRIPT.md](docs/DEMO_SCRIPT.md) - step-by-step script to demonstrate every assignment requirement.
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) - design, data model, security and persistence details.
- [docs/MANUAL_TEST_CHECKLIST.md](docs/MANUAL_TEST_CHECKLIST.md) - manual test cases with expected results.

## Team and GitHub contribution workflow

The assignment requires **at least four team members to contribute actively**, with contributions recorded on GitHub **at least five days before the project discussion**.

| Member | GitHub username | Area of ownership |
|---|---|---|
| Member 1 - Mohamed Tarek | MohamedTarek2412 | Domain rules (types, validation), input dialogs, solution structure and CI, README; integration lead |
| Member 2 | MohmedMoOOO | Student operations, authorization, session state; architecture document |
| Member 3 | tawfikcode | Statistics, report screens and styling; demo script |
| Member 4 | Shimaafekry | Authentication, seed data, sign-in window, user-file validation |
| Member 5 | sama1507 | JSON persistence and first-run rules; data format document |
| Member 6 | JanaNader146 | Backup recovery, startup flow, single-instance lock; recovery guide |
| Member 7 | Malak-Yasser-Galal | Main window, student and grade screens, manual testing |

_(Usernames for Members 2-6 are the GitHub accounts their commits are linked to; Member 7's username was provided by the team.)_

Workflow:

1. **Use your own identity.** Before the first commit run `git config user.name "Your Name"` and `git config user.email "your-github-email"`, so commits are credited to you.
2. **One branch per task**, named `feature/<area>-<topic>` (for example `feature/data-recovery`). Do not work directly on `main`.
3. **Small commits** with short imperative messages ("Add pass-rate calculation").
4. **Open a pull request** to `main` for every branch. A teammate reviews it; CI (build and tests) must be green before merging.
5. **Keep tests passing**: run `dotnet build` and `dotnet test` before pushing.
6. **Recommended repository settings** (set by the repository owner on GitHub): protect `main`, require pull requests and the CI check, and require one approval.
7. **Deadline**: every member's commits and merged pull requests must be on GitHub at least five days before the discussion. Check the *Insights -> Contributors* page to confirm.

## Known limitations

- Windows only (Windows Forms).
- There is no user-management or password-change screen; the two demo accounts are fixed. Anyone who can edit `users.json` on the machine can change accounts - the application trusts the local file system.
- Not DPI-aware: on high-scaling displays Windows enlarges the window slightly blurrily.
- The recovery feature restores the single previous version (`.bak`); changes made after that backup are lost.
- Losing `users.json` without a copy or `.bak` means the installation cannot start (by design - see *Recovery*); there is no tool to create a new user database for existing student data other than starting from a new data folder.
- The "top performer" and "lowest performer" are decided on the rounded average; when two students have the same rounded average, the one listed first is shown.
- The tables show scores with at most two decimals, while the edit dialog shows the exact stored value.
- Grade columns are not sortable; the Reports ranking is the sorted view.
