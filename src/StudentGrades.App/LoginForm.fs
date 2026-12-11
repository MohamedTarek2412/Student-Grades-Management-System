module StudentGrades.App.LoginForm

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

/// Shows the sign-in window. Returns the authenticated user, or None if the window was closed.
/// `onAuthenticated` receives the user and the password that was just verified (used to upgrade old hashes).
let show (users: User list) (onAuthenticated: User -> string -> unit) : User option =
    use f = new Form()
    f.Text <- "Student Grades Management System - Sign in"
    f.StartPosition <- FormStartPosition.CenterScreen
    f.FormBorderStyle <- FormBorderStyle.FixedSingle
    f.MaximizeBox <- false
    f.BackColor <- surface
    f.Font <- body
    f.ClientSize <- Size(860, 520)

    // brand panel
    let brandPanel = new Panel(Dock = DockStyle.Left, Width = 340, BackColor = navy)
    let logo = makeLabel "Student Grades" brand Color.White
    logo.Location <- Point(36, 150)
    let logo2 = makeLabel "Management System" brand Color.White
    logo2.Location <- Point(36, 184)
    let tagline = new Label(Text = "Track students, grades and class performance in one place.", Font = body, ForeColor = textOnNavy,
                            Location = Point(38, 236), Size = Size(270, 70), AutoSize = false, BackColor = Color.Transparent)
    addAll brandPanel [ logo; logo2; tagline ]

    // form panel
    let title = makeLabel "Welcome back" heading textDark
    title.Location <- Point(390, 110)
    let sub = makeLabel "Sign in to continue" body textMuted
    sub.Location <- Point(392, 148)
    let userLabel = makeLabel "Username" bodyBold textDark
    userLabel.Location <- Point(392, 196)
    let userBox = new TextBox(Font = new Font("Segoe UI", 11f), Location = Point(392, 222), Width = 420)
    let passLabel = makeLabel "Password" bodyBold textDark
    passLabel.Location <- Point(392, 270)
    let passBox = new TextBox(Font = new Font("Segoe UI", 11f), Location = Point(392, 296), Width = 420, UseSystemPasswordChar = true)
    let error = new Label(ForeColor = danger, Font = small, Location = Point(392, 340), Size = Size(420, 24), AutoSize = false)

    let result: User option ref = ref None
    let signIn () =
        if userBox.Text.Trim() = "" || passBox.Text = "" then
            error.Text <- "Enter your username and password."
        else
            match Auth.login users userBox.Text passBox.Text with
            | Ok user ->
                onAuthenticated user passBox.Text
                result.Value <- Some user
                f.DialogResult <- DialogResult.OK
            | Error e ->
                error.Text <- StudentGrades.App.Messages.describe e
                passBox.Clear()
                passBox.Focus() |> ignore
    let button = makeButton "Sign in" Primary signIn
    button.MinimumSize <- Size(420, 44)
    button.Location <- Point(392, 372)
    addAll f [ brandPanel; title; sub; userLabel; userBox; passLabel; passBox; error; button ]
    f.AcceptButton <- button
    f.ActiveControl <- userBox
    f.ShowDialog() |> ignore
    result.Value
