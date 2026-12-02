module StudentGrades.App.Dialogs

open System
open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

let private baseForm (title: string) (width: int) (height: int) : Form =
    let f = new Form()
    f.Text <- title
    f.StartPosition <- FormStartPosition.CenterParent
    f.FormBorderStyle <- FormBorderStyle.FixedDialog
    f.MaximizeBox <- false
    f.MinimizeBox <- false
    f.ShowInTaskbar <- false
    f.BackColor <- surface
    f.Font <- body
    f.ClientSize <- Size(width, height)
    f

let private fieldLabel (text: string) (x: int) (y: int) : Label =
    let l = makeLabel text bodyBold textDark
    l.Location <- Point(x, y)
    l

let private textBox (text: string) (x: int) (y: int) (width: int) : TextBox =
    new TextBox(Text = text, Font = body, Location = Point(x, y), Width = width)

let private errorLabel (x: int) (y: int) (width: int) : Label =
    new Label(ForeColor = danger, Font = small, Location = Point(x, y), Size = Size(width, 40), AutoSize = false)

let private buttonRow (x: int) (y: int) (width: int) (buttons: Button list) : FlowLayoutPanel =
    let p = new FlowLayoutPanel(Location = Point(x, y), Size = Size(width, 46), FlowDirection = FlowDirection.RightToLeft)
    for b in buttons do
        p.Controls.Add b
    p

/// Message box helpers so every screen reports problems the same way.
let showError (owner: IWin32Window) (message: string) =
    MessageBox.Show(owner, message, "Action failed", MessageBoxButtons.OK, MessageBoxIcon.Warning) |> ignore

let confirm (owner: IWin32Window) (message: string) : bool =
    let answer =
        MessageBox.Show(owner, message, "Please confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
    answer = DialogResult.Yes

/// Add/edit student dialog. `onSubmit` runs the real operation; on Error the message is shown
/// inside the dialog and it stays open. Returns true if the operation succeeded.
let showStudentEditor
    (owner: IWin32Window)
    (title: string)
    (initialId: string)
    (initialName: string)
    (onSubmit: string -> string -> Result<unit, string>)
    : bool =
    use f = baseForm title 440 290
    let idBox = textBox initialId 28 50 384
    let nameBox = textBox initialName 28 124 384
    let error = errorLabel 28 162 384
    let save =
        makeButton "Save" Primary (fun () ->
            match onSubmit idBox.Text nameBox.Text with
            | Ok() -> f.DialogResult <- DialogResult.OK
            | Error m -> error.Text <- m)
    let cancel = makeButton "Cancel" Secondary ignore
    cancel.DialogResult <- DialogResult.Cancel
    addAll f [ fieldLabel "Student ID" 28 24; idBox; fieldLabel "Full name" 28 98; nameBox; error
               buttonRow 28 222 384 [ save; cancel ] ]
    f.AcceptButton <- save
    f.CancelButton <- cancel
    f.ShowDialog owner = DialogResult.OK

/// Add/edit grade dialog. When editing, the course name is fixed (it identifies the grade).
let showGradeEditor
    (owner: IWin32Window)
    (title: string)
    (initialCourse: string)
    (initialScore: string)
    (courseLocked: bool)
    (onSubmit: string -> float -> Result<unit, string>)
    : bool =
    use f = baseForm title 440 290
    let courseBox = textBox initialCourse 28 50 384
    courseBox.ReadOnly <- courseLocked
    let scoreBox = textBox initialScore 28 124 384
    let error = errorLabel 28 162 384
    let save =
        makeButton "Save" Primary (fun () ->
            match Validation.parseScore scoreBox.Text with
            | Error e -> error.Text <- Messages.describe e
            | Ok score ->
                match onSubmit courseBox.Text score with
                | Ok() -> f.DialogResult <- DialogResult.OK
                | Error m -> error.Text <- m)
    let cancel = makeButton "Cancel" Secondary ignore
    cancel.DialogResult <- DialogResult.Cancel
    addAll f [ fieldLabel "Course" 28 24; courseBox; fieldLabel "Score (0 - 100)" 28 98; scoreBox; error
               buttonRow 28 222 384 [ save; cancel ] ]
    f.AcceptButton <- save
    f.CancelButton <- cancel
    f.ActiveControl <- (if courseLocked then scoreBox :> Control else courseBox :> Control)
    f.ShowDialog owner = DialogResult.OK

/// Read-only student profile with grades, average and result.
let showStudentDetails (owner: IWin32Window) (student: Student) =
    use f = baseForm (sprintf "Student details - %s" student.Name) 560 500
    let name = makeLabel student.Name heading textDark
    name.Location <- Point(28, 22)
    let idLine = makeLabel (sprintf "ID: %s" student.Id) body textMuted
    idLine.Location <- Point(30, 58)
    let avg = makeLabel (sprintf "Average: %s" (Format.average (Statistics.studentAverage student))) bodyBold textDark
    avg.Location <- Point(30, 92)
    let status = Format.studentStatus student
    let statusLabel =
        makeLabel (sprintf "Result: %s" status) bodyBold
            (match status with
             | "Passed" -> success
             | "Failed" -> danger
             | _ -> textMuted)
    statusLabel.Location <- Point(250, 92)
    let grid = new DataGridView()
    styleGrid grid
    addColumn grid "Course" "Course" 70.0 left
    addColumn grid "Score" "Score" 30.0 right
    for g in student.Grades do
        grid.Rows.Add([| box g.Course; box (Format.score g.Score) |]) |> ignore
    grid.ClearSelection()
    let holder = new Panel(Location = Point(28, 130), Size = Size(504, 280))
    holder.Controls.Add grid
    if student.Grades.IsEmpty then
        let none = makeLabel "No grades have been recorded for this student." body textMuted
        none.Location <- Point(30, 424)
        f.Controls.Add none
    let close = makeButton "Close" Primary ignore
    close.DialogResult <- DialogResult.Cancel
    addAll f [ name; idLine; avg; statusLabel; holder; buttonRow 28 444 504 [ close ] ]
    f.CancelButton <- close
    f.AcceptButton <- close
    f.Shown.Add(fun _ -> grid.ClearSelection())
    f.ShowDialog owner |> ignore
