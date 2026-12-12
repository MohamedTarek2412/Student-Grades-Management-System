module StudentGrades.App.GradesView

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

/// Grades of one student: add / edit / remove (Admin), average and Pass/Fail result.
let create (state: AppState) (onChanged: unit -> unit) : View =
    let root = new Panel(Dock = DockStyle.Fill, BackColor = background, Padding = Padding(20))

    let ids = ResizeArray<string>()
    let combo = new ComboBox(Font = body, DropDownStyle = ComboBoxStyle.DropDownList, Width = 420)
    let pickLabel = makeLabel "Student" bodyBold textDark
    let picker = new FlowLayoutPanel(Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent)
    pickLabel.Margin <- Padding(0, 8, 12, 0)
    addAll picker [ pickLabel; combo ]

    let avgCard = makeCard "Average" blue
    let statusCard = makeCard "Result" navy
    let countCard = makeCard "Courses" navy
    let summary = makeTable (SizeType.Percent, [ 33.34f; 33.33f; 33.33f ]) [ SizeType.Percent, 100.0f ]
    summary.Controls.Add(avgCard.Panel, 0, 0)
    summary.Controls.Add(statusCard.Panel, 1, 0)
    summary.Controls.Add(countCard.Panel, 2, 0)

    let grid = new DataGridView()
    styleGrid grid
    addColumn grid "Course" "Course" 70.0 left
    addColumn grid "Score" "Score" 30.0 right

    let owner () = root.FindForm() :> IWin32Window
    let currentStudent () =
        if combo.SelectedIndex >= 0 && combo.SelectedIndex < ids.Count then state.Find ids.[combo.SelectedIndex] else None
    let selectedCourse () = selectedKey grid

    let addBtn =
        makeButton "Add grade" Primary (fun () ->
            match currentStudent () with
            | None -> ()
            | Some s ->
                if Dialogs.showGradeEditor (owner ()) (sprintf "Add grade - %s" s.Name) "" "" false (fun c sc -> state.AddGrade(s.Id, c, sc)) then
                    onChanged ())
    let editBtn =
        makeButton "Edit grade" Secondary (fun () ->
            match currentStudent (), selectedCourse () with
            | Some s, Some course ->
                let current = s.Grades |> List.tryFind (fun g -> g.Course = course)
                let score = current |> Option.map (fun g -> Format.scoreExact g.Score) |> Option.defaultValue ""
                if Dialogs.showGradeEditor (owner ()) (sprintf "Edit grade - %s" s.Name) course score true (fun c sc -> state.EditGrade(s.Id, c, sc)) then
                    onChanged ()
            | _ -> ())
    let removeBtn =
        makeButton "Remove grade" Danger (fun () ->
            match currentStudent (), selectedCourse () with
            | Some s, Some course ->
                if Dialogs.confirm (owner ()) (sprintf "Remove the %s grade of %s?" course s.Name) then
                    match state.RemoveGrade(s.Id, course) with
                    | Ok() -> onChanged ()
                    | Error m -> Dialogs.showError (owner ()) m
            | _ -> ())
    let canManage = state.Can ManageGrades
    addBtn.Visible <- canManage
    editBtn.Visible <- canManage
    removeBtn.Visible <- canManage

    let buttons = new FlowLayoutPanel(Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent)
    addAll buttons [ addBtn; editBtn; removeBtn ]
    let hint = makeLabel "" body textMuted
    hint.Margin <- Padding(8, 10, 0, 0)
    buttons.Controls.Add hint

    let gridHolder = makeSurface ()
    gridHolder.Margin <- Padding(0)
    gridHolder.Controls.Add grid

    let layout =
        makeTable (SizeType.Percent, [ 100.0f ])
            [ SizeType.Absolute, 52.0f; SizeType.Absolute, 130.0f; SizeType.Absolute, 54.0f; SizeType.Percent, 100.0f ]
    layout.Controls.Add(picker, 0, 0)
    layout.Controls.Add(summary, 0, 1)
    layout.Controls.Add(buttons, 0, 2)
    layout.Controls.Add(gridHolder, 0, 3)
    root.Controls.Add layout

    let updateButtons () =
        let hasStudent = (currentStudent ()).IsSome
        let hasGrade = (selectedCourse ()).IsSome
        addBtn.Enabled <- hasStudent
        editBtn.Enabled <- hasGrade
        removeBtn.Enabled <- hasGrade

    let showGrades () =
        let keep = selectedKey grid
        grid.Rows.Clear()
        match currentStudent () with
        | None ->
            avgCard.Value.Text <- "—"
            avgCard.Caption.Text <- "No student selected"
            statusCard.Value.Text <- "—"
            statusCard.Value.ForeColor <- textMuted
            statusCard.Caption.Text <- ""
            countCard.Value.Text <- "0"
            countCard.Caption.Text <- ""
            hint.Text <- "Add a student first on the Students screen."
        | Some s ->
            for g in s.Grades do
                grid.Rows.Add([| box g.Course; box (Format.score g.Score) |]) |> ignore
            reselect grid keep
            let status = Format.studentStatus s
            avgCard.Value.Text <- Format.average (Statistics.studentAverage s)
            avgCard.Caption.Text <- s.Name
            statusCard.Value.Text <- status
            statusCard.Value.ForeColor <-
                match status with
                | "Passed" -> success
                | "Failed" -> danger
                | _ -> textMuted
            statusCard.Caption.Text <- sprintf "Pass mark is %g" Constants.PassMark
            countCard.Value.Text <- string s.Grades.Length
            countCard.Caption.Text <- s.Id
            hint.Text <- if s.Grades.IsEmpty then "No grades yet." else ""
        updateButtons ()

    let loading = ref false
    let reload () =
        loading.Value <- true
        let wanted = state.SelectedStudentId
        ids.Clear()
        combo.Items.Clear()
        for s in state.Students do
            ids.Add s.Id
            combo.Items.Add(sprintf "%s  -  %s" s.Id s.Name) |> ignore
        let index =
            wanted
            |> Option.bind (fun w -> ids |> Seq.tryFindIndex (fun i -> System.String.Equals(i, w, System.StringComparison.OrdinalIgnoreCase)))
            |> Option.orElse (if ids.Count > 0 then Some 0 else None)
        combo.SelectedIndex <- defaultArg index -1
        loading.Value <- false
        showGrades ()

    combo.SelectedIndexChanged.Add(fun _ ->
        if not loading.Value then
            if combo.SelectedIndex >= 0 then
                state.SelectedStudentId <- Some ids.[combo.SelectedIndex]
            showGrades ())
    grid.SelectionChanged.Add(fun _ -> updateButtons ())

    { Root = root; Reload = reload }
