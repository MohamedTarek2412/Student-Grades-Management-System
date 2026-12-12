module UiSmokeTests

open System
open System.Runtime.ExceptionServices
open System.Threading
open System.Drawing
open System.Windows.Forms
open Xunit
open StudentGrades.Core
open StudentGrades.Data
open StudentGrades.App
open TestHelpers
open RepositoryTests

/// WinForms needs a single-threaded apartment. Safety nets so a FAILING test fails instead of hanging:
/// exceptions raised inside event handlers (e.g. a failed assertion in a timer) are rethrown instead of
/// opening Windows' modal error box, and the whole call gives up after 90 seconds.
let private runSta (f: unit -> unit) =
    let error: ExceptionDispatchInfo option ref = ref None
    let body () =
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, true)
        try f () with e -> error.Value <- Some(ExceptionDispatchInfo.Capture e)
    let t = Thread(body, 4 * 1024 * 1024)
    t.SetApartmentState ApartmentState.STA
    t.IsBackground <- true
    t.Start()
    if not (t.Join(TimeSpan.FromSeconds 90.0)) then
        failwith "UI test did not finish within 90 seconds (a dialog probably stayed open)"
    error.Value |> Option.iter (fun e -> e.Throw())

let rec private allControls (c: Control) : Control list = c :: [ for x in c.Controls do yield! allControls x ]

/// Opens the real main window (off-screen) for the given demo account and runs `check`.
let private withMainForm (username: string) (check: Form -> AppState -> unit) =
    withTempDir (fun dir ->
        runSta (fun () ->
            let users, students = JsonRepository.loadOrSeed dir |> ok
            let user = users |> List.find (fun u -> u.Username = username)
            let state = AppState(JsonRepository.create dir, user, students)
            use form = MainForm.create state (ref false)
            form.StartPosition <- FormStartPosition.Manual
            form.Location <- Point(-4000, 0)
            form.ShowInTaskbar <- false
            form.Show()
            Application.DoEvents()
            try
                check form state
            finally
                form.Close()))

let private goTo (form: Form) (page: string) =
    let nav = allControls form |> List.pick (function :? Button as b when b.Text = page -> Some b | _ -> None)
    nav.PerformClick()
    Application.DoEvents()

let private visibleButtons (form: Form) =
    allControls form
    |> List.choose (function :? Button as b when b.Visible -> Some b.Text | _ -> None)

let private visibleGrids (form: Form) =
    allControls form |> List.choose (function :? DataGridView as g when g.Visible -> Some g | _ -> None)

let private visibleLabels (form: Form) =
    allControls form |> List.choose (function :? Label as l when l.Visible -> Some l.Text | _ -> None)

[<Fact>]
let ``admin sees every management button`` () =
    withMainForm "admin" (fun form _ ->
        goTo form "Students"
        let b = visibleButtons form
        for name in [ "Add student"; "Edit"; "Delete"; "View details"; "Open grades" ] do
            Assert.Contains(name, b)
        goTo form "Grades"
        let g = visibleButtons form
        for name in [ "Add grade"; "Edit grade"; "Remove grade" ] do
            Assert.Contains(name, g)
        Assert.Contains("ADMIN - FULL ACCESS", visibleLabels form))

[<Fact>]
let ``viewer sees read-only controls only`` () =
    withMainForm "viewer" (fun form _ ->
        goTo form "Students"
        let b = visibleButtons form
        for name in [ "Add student"; "Edit"; "Delete" ] do
            Assert.DoesNotContain(name, b)
        Assert.Contains("View details", b)
        goTo form "Grades"
        let g = visibleButtons form
        for name in [ "Add grade"; "Edit grade"; "Remove grade" ] do
            Assert.DoesNotContain(name, g)
        goTo form "Reports"
        Assert.Contains("VIEWER - READ ONLY", visibleLabels form))

[<Fact>]
let ``students screen lists all students and search filters them`` () =
    withMainForm "viewer" (fun form state ->
        goTo form "Students"
        let grid = visibleGrids form |> List.head
        Assert.Equal(state.Students.Length, grid.Rows.Count)
        let search = allControls form |> List.pick (function :? TextBox as t when t.Visible -> Some t | _ -> None)
        search.Text <- "amina"
        Assert.Equal(1, grid.Rows.Count)
        Assert.Equal("S1001", string grid.Rows.[0].Cells.[0].Value)
        search.Text <- "s100"
        Assert.Equal(state.Students.Length, grid.Rows.Count)
        search.Text <- "no such student"
        Assert.Equal(0, grid.Rows.Count))

[<Fact>]
let ``screens refresh after the data changes`` () =
    withMainForm "admin" (fun form state ->
        goTo form "Students"
        let before = (visibleGrids form |> List.head).Rows.Count
        state.AddStudent("S3000", "New Student") |> ok
        state.AddGrade("S3000", "Biology", 88.0) |> ok
        goTo form "Dashboard"
        goTo form "Students"
        Assert.Equal(before + 1, (visibleGrids form |> List.head).Rows.Count)
        goTo form "Reports"
        let ranking = visibleGrids form |> List.find (fun g -> g.Columns.Contains "Rank")
        Assert.Contains("S3000", [ for r in Seq.cast<DataGridViewRow> ranking.Rows -> string r.Cells.[1].Value ]))

[<Fact>]
let ``dashboard and reports show the class statistics`` () =
    withMainForm "viewer" (fun form state ->
        goTo form "Dashboard"
        let labels = visibleLabels form
        let s = state.Stats()
        Assert.Contains(string s.StudentCount, labels)
        Assert.Contains(string s.PassedCount, labels)
        Assert.Contains(string s.FailedCount, labels)
        Assert.Contains(Format.percent s.PassRate, labels)
        Assert.Contains(Format.percent s.FailRate, labels)
        Assert.Contains(Format.average s.ClassAverage, labels)
        goTo form "Reports"
        let stats = visibleGrids form |> List.find (fun g -> g.Columns.Contains "Metric")
        let rows = [ for r in Seq.cast<DataGridViewRow> stats.Rows -> string r.Cells.[0].Value, string r.Cells.[1].Value ]
        Assert.Contains(("Pass rate", Format.percent s.PassRate), rows))

[<Fact>]
let ``grades screen shows average and result for the selected student`` () =
    withMainForm "viewer" (fun form state ->
        state.SelectedStudentId <- Some "S1003" // a failing student in the demo data
        goTo form "Grades"
        let labels = visibleLabels form
        Assert.Contains("Failed", labels)
        Assert.Contains("45.0", labels)
        let grid = visibleGrids form |> List.head
        Assert.Equal(3, grid.Rows.Count))


// ---- sign-in window ----

/// Opens the real sign-in window, types the credentials, clicks "Sign in" and reports
/// (signed-in user, error message shown, upgrade callbacks received).
let private driveLogin (users: User list) (username: string) (password: string) =
    let result: User option ref = ref None
    let errorText = ref ""
    let callbacks = ResizeArray<User * string>()
    runSta (fun () ->
        let timer = new System.Windows.Forms.Timer(Interval = 300)
        timer.Tick.Add(fun _ ->
            timer.Stop()
            let f = Application.OpenForms.[0]
            let boxes = allControls f |> List.choose (function :? TextBox as b -> Some b | _ -> None)
            boxes.[0].Text <- username
            boxes.[1].Text <- password
            let signIn = allControls f |> List.pick (function :? Button as b when b.Text = "Sign in" -> Some b | _ -> None)
            signIn.PerformClick()
            if f.DialogResult <> DialogResult.OK then
                errorText.Value <-
                    allControls f
                    |> List.choose (function :? Label as l when l.ForeColor = Theme.danger -> Some l.Text | _ -> None)
                    |> String.concat ""
                f.Close())
        timer.Start()
        result.Value <- LoginForm.show users (fun u p -> callbacks.Add((u, p))))
    result.Value, errorText.Value, List.ofSeq callbacks

[<Fact>]
let ``sign-in window accepts the Admin and Viewer demo accounts`` () =
    let users = Seed.defaultUsers ()
    let admin, error, calls = driveLogin users Seed.AdminUsername Seed.AdminPassword
    Assert.Equal(Some Admin, admin |> Option.map (fun u -> u.Role))
    Assert.Equal("", error)
    Assert.Equal(1, calls.Length)
    let viewer, _, _ = driveLogin users "VIEWER" Seed.ViewerPassword
    Assert.Equal(Some Viewer, viewer |> Option.map (fun u -> u.Role))

[<Fact>]
let ``sign-in window shows the same message for a wrong password and an unknown user`` () =
    let users = Seed.defaultUsers ()
    let r1, wrongPassword, c1 = driveLogin users "admin" "nope"
    let r2, unknownUser, c2 = driveLogin users "ghost" "admin123"
    Assert.Equal(None, r1)
    Assert.Equal(None, r2)
    Assert.Equal("Invalid username or password.", wrongPassword)
    Assert.Equal(wrongPassword, unknownUser)
    Assert.Empty c1
    Assert.Empty c2

[<Fact>]
let ``sign-in window asks for both fields`` () =
    let users = Seed.defaultUsers ()
    for (u, p) in [ "", "admin123"; "admin", ""; "  ", "  " ] do
        let result, error, _ = driveLogin users u p
        Assert.Equal(None, result)
        Assert.Equal("Enter your username and password.", error)

// ---- real dialogs: N3 precision, N5 hidden characters / Arabic text ----

open System.Globalization

/// Runs `action` on the modal dialog that is about to open (the timer ticks inside its message loop).
/// A watchdog cancels the dialog if the action did not close it, so a bug shows up as a failed
/// assertion rather than a test that never returns.
let private onDialog (action: Form -> unit) =
    // Poll until a second form (the dialog) is really on screen instead of acting after a fixed
    // delay: a slow machine used to run the action against the main window before the dialog existed.
    let timer = new System.Windows.Forms.Timer(Interval = 50)
    let waited = System.Diagnostics.Stopwatch.StartNew()
    timer.Tick.Add(fun _ ->
        let forms = Application.OpenForms
        if forms.Count > 1 && forms.[forms.Count - 1].Visible && forms.[forms.Count - 1].IsHandleCreated then
            timer.Stop()
            timer.Dispose()
            let dialog = forms.[forms.Count - 1]
            let watchdog = new System.Windows.Forms.Timer(Interval = 8000)
            watchdog.Tick.Add(fun _ ->
                watchdog.Stop()
                watchdog.Dispose()
                if not dialog.IsDisposed && dialog.Visible then dialog.DialogResult <- DialogResult.Cancel)
            watchdog.Start()
            action dialog
        elif waited.Elapsed > System.TimeSpan.FromSeconds 20.0 then
            timer.Stop()
            timer.Dispose())
    timer.Start()

let private button (root: Control) (text: string) =
    allControls root |> List.pick (function :? Button as b when b.Text = text && b.Visible -> Some b | _ -> None)

let private textBoxes (root: Control) = allControls root |> List.choose (function :? TextBox as t -> Some t | _ -> None)

let private dialogError (root: Control) =
    allControls root
    |> List.choose (function :? Label as l when l.ForeColor = Theme.danger -> Some l.Text | _ -> None)
    |> String.concat ""

let private selectRow (grid: DataGridView) (key: string) =
    let row = grid.Rows |> Seq.cast<DataGridViewRow> |> Seq.find (fun r -> string r.Cells.[0].Value = key)
    grid.ClearSelection()
    row.Selected <- true
    grid.CurrentCell <- row.Cells.[0]

[<Theory>]
[<InlineData("en-US")>]
[<InlineData("de-DE")>]
[<InlineData("ar-EG")>]
[<InlineData("fr-FR")>]
let ``saving the edit-grade dialog without changes keeps the exact stored score`` (culture: string) =
    withMainForm "admin" (fun form state ->
        CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo culture
        let exact = 87.456 // more precision than the tables show (87.46)
        state.AddGrade("S1001", "Chemistry", exact) |> ok
        state.SelectedStudentId <- Some "S1001"
        goTo form "Grades"
        selectRow (visibleGrids form |> List.head) "Chemistry"
        let prefilled = ref ""
        onDialog (fun d ->
            prefilled.Value <- (textBoxes d).[1].Text // [course; score]
            (button d "Save").PerformClick())
        (button form "Edit grade").PerformClick()
        let stored = (state.Find "S1001" |> Option.get).Grades |> List.find (fun g -> g.Course = "Chemistry")
        Assert.Equal(exact, stored.Score) // bit-for-bit unchanged
        Assert.Equal(Format.scoreExact exact, prefilled.Value)
        Assert.NotEqual<string>(Format.score exact, prefilled.Value)) // the old behaviour pre-filled the rounded text

[<Fact>]
let ``editing the score in the dialog still changes it`` () =
    withMainForm "admin" (fun form state ->
        state.AddGrade("S1001", "Chemistry", 87.456) |> ok
        state.SelectedStudentId <- Some "S1001"
        goTo form "Grades"
        selectRow (visibleGrids form |> List.head) "Chemistry"
        onDialog (fun d ->
            (textBoxes d).[1].Text <- "91,25"
            (button d "Save").PerformClick())
        (button form "Edit grade").PerformClick()
        let stored = (state.Find "S1001" |> Option.get).Grades |> List.find (fun g -> g.Course = "Chemistry")
        Assert.Equal(91.25, stored.Score))

[<Fact>]
let ``the add-student dialog stores Arabic names and rejects hidden characters`` () =
    withMainForm "admin" (fun form state ->
        goTo form "Students"
        // 1. a hidden zero-width space in the ID: error shown inside the dialog, nothing added
        let message = ref ""
        onDialog (fun d ->
            let boxes = textBoxes d
            boxes.[0].Text <- "S\u200B9"
            boxes.[1].Text <- "Test"
            (button d "Save").PerformClick()
            message.Value <- dialogError d
            (button d "Cancel").PerformClick())
        (button form "Add student").PerformClick()
        Assert.Contains("invisible formatting", message.Value)
        Assert.True((state.Find "S9").IsNone)
        // 2. a right-to-left mark in the name is rejected too
        onDialog (fun d ->
            let boxes = textBoxes d
            boxes.[0].Text <- "S9"
            boxes.[1].Text <- "\u200Fأمينة"
            (button d "Save").PerformClick()
            message.Value <- dialogError d
            (button d "Cancel").PerformClick())
        (button form "Add student").PerformClick()
        Assert.Contains("invisible formatting", message.Value)
        // 3. genuine Arabic text (and a Persian ZWNJ word) is accepted unchanged
        let arabic = "أمينة خليل"
        onDialog (fun d ->
            let boxes = textBoxes d
            boxes.[0].Text <- "س-١٠٠١"
            boxes.[1].Text <- arabic
            (button d "Save").PerformClick())
        (button form "Add student").PerformClick()
        let saved = state.Find "س-١٠٠١" |> Option.get
        Assert.Equal(arabic, saved.Name)
        let persian = "می\u200Cخواهم"
        onDialog (fun d ->
            let boxes = textBoxes d
            boxes.[0].Text <- "S10"
            boxes.[1].Text <- persian
            (button d "Save").PerformClick())
        (button form "Add student").PerformClick()
        Assert.Equal(persian, (state.Find "S10" |> Option.get).Name))

[<Fact>]
let ``the grade dialog accepts a score pasted with direction marks and rejects negative zero text as 0`` () =
    withMainForm "admin" (fun form state ->
        state.SelectedStudentId <- Some "S1008"
        goTo form "Grades"
        onDialog (fun d ->
            let boxes = textBoxes d
            boxes.[0].Text <- "Biology"
            boxes.[1].Text <- "\u200F-0\u200F"
            (button d "Save").PerformClick())
        (button form "Add grade").PerformClick()
        let g = (state.Find "S1008" |> Option.get).Grades.Head
        Assert.Equal(0.0, g.Score)
        Assert.False(Double.IsNegative g.Score))
