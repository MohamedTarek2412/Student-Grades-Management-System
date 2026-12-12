module StudentGrades.App.MainForm

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

type Page =
    | Dashboard
    | Students
    | Grades
    | Reports

let private pageTitle page =
    match page with
    | Dashboard -> "Dashboard"
    | Students -> "Students"
    | Grades -> "Grades"
    | Reports -> "Reports"

/// Builds the main window (sidebar + header + screens). `logout` is set when the user signs out.
let create (state: AppState) (logout: bool ref) : Form =
    let form = new Form()
    form.Text <- "Student Grades Management System"
    form.StartPosition <- FormStartPosition.CenterScreen
    form.ClientSize <- Size(1240, 780)
    form.MinimumSize <- Size(1080, 680)
    form.BackColor <- background
    form.Font <- body

    // ---- screens ----
    let views = ResizeArray<Page * View>()
    let reloadAll () =
        for (_, v) in views do
            v.Reload()
    let navigate = ref (fun (_: Page) -> ())
    views.Add(Dashboard, DashboardView.create state)
    views.Add(Students, StudentsView.create state reloadAll (fun () -> navigate.Value Grades))
    views.Add(Grades, GradesView.create state reloadAll)
    views.Add(Reports, ReportsView.create state)

    // ---- content + header ----
    let content = new Panel(Dock = DockStyle.Fill, BackColor = background)
    for (_, v) in views do
        v.Root.Dock <- DockStyle.Fill
        v.Root.Visible <- false
        content.Controls.Add v.Root

    let header = new Panel(Dock = DockStyle.Top, Height = 70, BackColor = surface)
    header.Paint.Add(fun e ->
        use pen = new Pen(border)
        e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1))
    let titleLabel = makeLabel "" heading textDark
    titleLabel.Location <- Point(28, 18)
    let roleBadge = new Label(AutoSize = true, Font = smallBold, ForeColor = Color.White, Padding = Padding(10, 5, 10, 5))
    roleBadge.BackColor <- (if state.Role = Admin then blue else textMuted)
    roleBadge.Text <- (if state.Role = Admin then "ADMIN - FULL ACCESS" else "VIEWER - READ ONLY")
    roleBadge.Anchor <- AnchorStyles.Top ||| AnchorStyles.Right
    header.Controls.Add titleLabel
    header.Controls.Add roleBadge
    let placeBadge () = roleBadge.Location <- Point(header.Width - roleBadge.Width - 28, 22)
    header.Resize.Add(fun _ -> placeBadge ())

    let right = new Panel(Dock = DockStyle.Fill, BackColor = background)
    right.Controls.Add content
    right.Controls.Add header
    content.BringToFront()

    // ---- sidebar ----
    let sidebar = new Panel(Dock = DockStyle.Left, Width = 240, BackColor = navy)
    let brandPanel = new Panel(Dock = DockStyle.Top, Height = 96, BackColor = navy)
    let b1 = makeLabel "Student Grades" brand Color.White
    b1.Location <- Point(22, 24)
    let b2 = makeLabel "Management System" small textOnNavy
    b2.Location <- Point(24, 56)
    addAll brandPanel [ b1; b2 ]

    let nav = new FlowLayoutPanel(Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = navy)
    let navButtons = ResizeArray<Page * Button>()
    for (page, _) in views do
        let b = new Button()
        b.Text <- pageTitle page
        b.Font <- body
        b.FlatStyle <- FlatStyle.Flat
        b.FlatAppearance.BorderSize <- 0
        b.FlatAppearance.MouseOverBackColor <- navyHover
        b.Size <- Size(240, 50)
        b.Margin <- Padding(0)
        b.TextAlign <- ContentAlignment.MiddleLeft
        b.Padding <- Padding(26, 0, 0, 0)
        b.ForeColor <- textOnNavy
        b.BackColor <- navy
        b.UseVisualStyleBackColor <- false
        b.Cursor <- Cursors.Hand
        nav.Controls.Add b
        navButtons.Add(page, b)

    let userPanel = new Panel(Dock = DockStyle.Bottom, Height = 150, BackColor = navy)
    let signedIn = makeLabel "SIGNED IN AS" smallBold textOnNavy
    signedIn.Location <- Point(24, 14)
    let userName = makeLabel state.User.Username bodyBold Color.White
    userName.Location <- Point(24, 36)
    let roleName = makeLabel (string state.Role) small textOnNavy
    roleName.Location <- Point(26, 62)
    let logoutBtn =
        makeButton "Sign out" Secondary (fun () ->
            logout.Value <- true
            form.Close())
    logoutBtn.MinimumSize <- Size(192, 38)
    logoutBtn.Location <- Point(24, 94)
    addAll userPanel [ signedIn; userName; roleName; logoutBtn ]

    sidebar.Controls.Add nav
    sidebar.Controls.Add brandPanel
    sidebar.Controls.Add userPanel
    nav.BringToFront()

    form.Controls.Add right
    form.Controls.Add sidebar
    right.BringToFront()

    // ---- navigation ----
    let show (page: Page) =
        for (p, v) in views do
            v.Root.Visible <- (p = page)
            if p = page then
                v.Reload()
        for (p, b) in navButtons do
            b.BackColor <- (if p = page then blue else navy)
            b.ForeColor <- (if p = page then Color.White else textOnNavy)
            b.Font <- (if p = page then bodyBold else body)
        titleLabel.Text <- pageTitle page
    navigate.Value <- show
    for (page, b) in navButtons do
        b.Click.Add(fun _ -> show page)

    form.Load.Add(fun _ ->
        placeBadge ()
        show Dashboard)
    form

/// Shows the main window modally. Returns true if the user chose to sign out (false = window closed).
let show (state: AppState) : bool =
    let logout = ref false
    use form = create state logout
    form.ShowDialog() |> ignore
    logout.Value
