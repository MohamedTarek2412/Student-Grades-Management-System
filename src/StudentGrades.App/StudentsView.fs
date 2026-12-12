module StudentGrades.App.StudentsView

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

/// Student list with search and (for Admin) add / edit / delete.
/// `onChanged` reloads every screen after a successful change; `openGrades` jumps to the Grades screen.
let create (state: AppState) (onChanged: unit -> unit) (openGrades: unit -> unit) : View =
    let root = new Panel(Dock = DockStyle.Fill, BackColor = background, Padding = Padding(20))

    let grid = new DataGridView()
    styleGrid grid
    addColumn grid "Id" "ID" 14.0 left
    addColumn grid "Name" "Name" 32.0 left
    addColumn grid "Courses" "Courses" 12.0 right
    addColumn grid "Average" "Average" 14.0 right
    addColumn grid "Status" "Status" 16.0 left
    colorStatusColumn grid "Status"

    let search = new TextBox(Font = body, Width = 280, PlaceholderText = "Search by ID or name")
    search.Margin <- Padding(0, 6, 18, 0)
    let count = makeLabel "" small textMuted
    let owner () = root.FindForm() :> IWin32Window
    let selected () = selectedKey grid |> Option.bind state.Find

    let addBtn =
        makeButton "Add student" Primary (fun () ->
            if Dialogs.showStudentEditor (owner ()) "Add student" "" "" (fun id name -> state.AddStudent(id, name)) then
                onChanged ())
    let editBtn =
        makeButton "Edit" Secondary (fun () ->
            match selected () with
            | None -> ()
            | Some s ->
                if Dialogs.showStudentEditor (owner ()) "Edit student" s.Id s.Name (fun id name -> state.EditStudent(s.Id, id, name)) then
                    onChanged ())
    let deleteBtn =
        makeButton "Delete" Danger (fun () ->
            match selected () with
            | None -> ()
            | Some s ->
                if Dialogs.confirm (owner ()) (sprintf "Delete %s (%s) and all of their grades?\nThis cannot be undone." s.Name s.Id) then
                    match state.RemoveStudent s.Id with
                    | Ok() -> onChanged ()
                    | Error m -> Dialogs.showError (owner ()) m)
    let detailsBtn =
        makeButton "View details" Secondary (fun () ->
            selected () |> Option.iter (fun s -> Dialogs.showStudentDetails (owner ()) s))
    let gradesBtn =
        makeButton "Open grades" Secondary (fun () ->
            if (selected ()).IsSome then openGrades ())

    let canManage = state.Can ManageStudents
    addBtn.Visible <- canManage
    editBtn.Visible <- canManage
    deleteBtn.Visible <- canManage

    let toolbar = new FlowLayoutPanel(Dock = DockStyle.Fill, WrapContents = false, BackColor = Color.Transparent)
    addAll toolbar [ search; addBtn; editBtn; deleteBtn; detailsBtn; gradesBtn ]

    let footer = new Panel(Dock = DockStyle.Fill)
    count.Location <- Point(2, 6)
    footer.Controls.Add count

    let layout = makeTable (SizeType.Percent, [ 100.0f ]) [ SizeType.Absolute, 56.0f; SizeType.Percent, 100.0f; SizeType.Absolute, 30.0f ]
    let gridHolder = makeSurface ()
    gridHolder.Margin <- Padding(0)
    gridHolder.Controls.Add grid
    layout.Controls.Add(toolbar, 0, 0)
    layout.Controls.Add(gridHolder, 0, 1)
    layout.Controls.Add(footer, 0, 2)
    root.Controls.Add layout

    let updateButtons () =
        let has = (selectedKey grid).IsSome
        editBtn.Enabled <- has
        deleteBtn.Enabled <- has
        detailsBtn.Enabled <- has
        gradesBtn.Enabled <- has

    let reload () =
        let keep = selectedKey grid |> Option.orElse state.SelectedStudentId
        grid.Rows.Clear()
        let shown = state.Search search.Text
        for s in shown do
            grid.Rows.Add(
                [| box s.Id
                   box s.Name
                   box s.Grades.Length
                   box (Format.average (Statistics.studentAverage s))
                   box (Format.studentStatus s) |]
            )
            |> ignore
        reselect grid keep
        count.Text <- sprintf "Showing %d of %d students" shown.Length state.Students.Length
        updateButtons ()

    search.TextChanged.Add(fun _ -> reload ())
    grid.SelectionChanged.Add(fun _ ->
        match selectedKey grid with
        | Some id -> state.SelectedStudentId <- Some id
        | None -> ()
        updateButtons ())
    grid.CellDoubleClick.Add(fun e ->
        if e.RowIndex >= 0 then
            selected () |> Option.iter (fun s -> Dialogs.showStudentDetails (owner ()) s))

    { Root = root; Reload = reload }
