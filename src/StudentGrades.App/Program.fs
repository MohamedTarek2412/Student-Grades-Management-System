module StudentGrades.App.Program

open System
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.Data

/// Data folder: %AppData%\StudentGrades, or the folder in SGMS_DATA_DIR (useful for demos and tests).
let private dataDirectory () =
    match Environment.GetEnvironmentVariable "SGMS_DATA_DIR" with
    | null
    | "" -> JsonRepository.defaultDirectory ()
    | dir -> dir

let private title = "Student Grades Management System"

let private showMessage (icon: MessageBoxIcon) (message: string) =
    MessageBox.Show(message, title, MessageBoxButtons.OK, icon) |> ignore

let private confirmRestore (prompt: string) : bool =
    let answer =
        MessageBox.Show(prompt, title + " - data problem", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
    answer = DialogResult.Yes

/// Sign-in / main-window loop. After a successful login, an account still using an older (weaker)
/// password hash is upgraded and saved; if that save fails the login still works.
let private runSessions (repo: Repository) (users: User list) (students: Student list) =
    let currentUsers = ref users
    let onAuthenticated (user: User) (password: string) =
        currentUsers.Value <- Startup.upgradeAfterLogin repo currentUsers.Value user password

    let rec session (students: Student list) =
        match LoginForm.show currentUsers.Value onAuthenticated with
        | None -> ()
        | Some user ->
            let current = currentUsers.Value |> List.find (fun u -> Keys.same u.Username user.Username)
            let state = AppState(repo, current, students)
            if MainForm.show state then
                session state.Students
    session students

[<EntryPoint; STAThread>]
let main _ =
    try
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault false
        // An unexpected error in an event handler shows a message instead of crashing the app.
        Application.SetUnhandledExceptionMode UnhandledExceptionMode.CatchException
        Application.ThreadException.Add(fun e ->
            showMessage MessageBoxIcon.Error (sprintf "An unexpected error occurred. Your saved data is not affected.\n\n%s" e.Exception.Message))

        let dir = dataDirectory ()
        match InstanceLock.tryAcquire dir with
        | Error AlreadyRunning ->
            showMessage MessageBoxIcon.Information "Student Grades Management System is already running.\nClose the other window first (two copies could overwrite each other's changes)."
            1
        | Error(CannotCreate reason) ->
            showMessage MessageBoxIcon.Error (sprintf "Cannot start: the data folder '%s' is not usable.\n\n%s" dir reason)
            1
        | Ok instanceLock ->
            use _lock = instanceLock
            match Startup.loadData dir confirmRestore (showMessage MessageBoxIcon.Information) with
            | Failed message ->
                showMessage MessageBoxIcon.Error (message + "\n\nThe application will close.")
                1
            | Ready(users, students) ->
                runSessions (JsonRepository.create dir) users students
                0
    with e ->
        showMessage MessageBoxIcon.Error (sprintf "The application could not start.\n\n%s" e.Message)
        1
