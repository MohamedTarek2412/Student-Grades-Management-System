module StudentGrades.App.Theme

open System.Drawing
open System.Windows.Forms

// ---- palette (navy / blue academic theme) ----
let navy = Color.FromArgb(11, 37, 69)
let navyHover = Color.FromArgb(22, 55, 102)
let blue = Color.FromArgb(37, 99, 235)
let blueDark = Color.FromArgb(29, 78, 216)
let blueSoft = Color.FromArgb(219, 234, 254)
let background = Color.FromArgb(241, 245, 251)
let surface = Color.White
let textDark = Color.FromArgb(22, 36, 58)
let textMuted = Color.FromArgb(100, 116, 139)
let textOnNavy = Color.FromArgb(203, 213, 232)
let border = Color.FromArgb(214, 223, 236)
let success = Color.FromArgb(21, 128, 90)
let danger = Color.FromArgb(190, 42, 58)
let amber = Color.FromArgb(180, 110, 10)

// ---- typography ----
let private fontName = "Segoe UI"
let body = new Font(fontName, 10f)
let bodyBold = new Font(fontName, 10f, FontStyle.Bold)
let small = new Font(fontName, 9f)
let smallBold = new Font(fontName, 9f, FontStyle.Bold)
let heading = new Font(fontName, 16f, FontStyle.Bold)
let display = new Font(fontName, 24f, FontStyle.Bold)
let brand = new Font(fontName, 15f, FontStyle.Bold)

/// A screen: its root control and a function that re-reads the state and redraws.
type View = { Root: Control; Reload: unit -> unit }

type ButtonKind =
    | Primary
    | Secondary
    | Danger

let addAll (parent: Control) (children: Control list) =
    for c in children do
        parent.Controls.Add c

let makeLabel (text: string) (font: Font) (color: Color) : Label =
    new Label(Text = text, Font = font, ForeColor = color, AutoSize = true, BackColor = Color.Transparent)

let private paintButton (b: Button) (kind: ButtonKind) =
    if b.Enabled then
        let back, fore, hover, edge =
            match kind with
            | Primary -> blue, Color.White, blueDark, blue
            | Secondary -> surface, textDark, Color.FromArgb(232, 238, 248), border
            | Danger -> danger, Color.White, Color.FromArgb(155, 30, 46), danger
        b.BackColor <- back
        b.ForeColor <- fore
        b.FlatAppearance.BorderColor <- edge
        b.FlatAppearance.MouseOverBackColor <- hover
        b.Cursor <- Cursors.Hand
    else
        let off = Color.FromArgb(226, 232, 240)
        b.BackColor <- off
        b.ForeColor <- Color.FromArgb(148, 163, 184)
        b.FlatAppearance.BorderColor <- off
        b.FlatAppearance.MouseOverBackColor <- off
        b.Cursor <- Cursors.Default

let makeButton (text: string) (kind: ButtonKind) (onClick: unit -> unit) : Button =
    let b = new Button()
    b.Text <- text
    b.Font <- bodyBold
    b.FlatStyle <- FlatStyle.Flat
    b.FlatAppearance.BorderSize <- 1
    b.AutoSize <- true
    b.AutoSizeMode <- AutoSizeMode.GrowAndShrink
    b.MinimumSize <- Size(110, 38)
    b.Padding <- Padding(12, 0, 12, 0)
    b.Margin <- Padding(0, 0, 10, 0)
    b.UseVisualStyleBackColor <- false
    paintButton b kind
    b.EnabledChanged.Add(fun _ -> paintButton b kind)
    b.Click.Add(fun _ -> onClick ())
    b

// ---- grids ----

let styleGrid (g: DataGridView) =
    g.Dock <- DockStyle.Fill
    g.BackgroundColor <- surface
    g.BorderStyle <- BorderStyle.None
    g.CellBorderStyle <- DataGridViewCellBorderStyle.SingleHorizontal
    g.GridColor <- Color.FromArgb(230, 236, 245)
    g.EnableHeadersVisualStyles <- false
    g.ColumnHeadersBorderStyle <- DataGridViewHeaderBorderStyle.None
    g.ColumnHeadersHeightSizeMode <- DataGridViewColumnHeadersHeightSizeMode.DisableResizing
    g.ColumnHeadersHeight <- 42
    g.ColumnHeadersDefaultCellStyle.BackColor <- navy
    g.ColumnHeadersDefaultCellStyle.ForeColor <- Color.White
    g.ColumnHeadersDefaultCellStyle.Font <- bodyBold
    g.ColumnHeadersDefaultCellStyle.SelectionBackColor <- navy
    g.ColumnHeadersDefaultCellStyle.Padding <- Padding(8, 0, 8, 0)
    g.RowHeadersVisible <- false
    g.RowTemplate.Height <- 38
    g.DefaultCellStyle.Font <- body
    g.DefaultCellStyle.ForeColor <- textDark
    g.DefaultCellStyle.BackColor <- surface
    g.DefaultCellStyle.SelectionBackColor <- blueSoft
    g.DefaultCellStyle.SelectionForeColor <- textDark
    g.DefaultCellStyle.Padding <- Padding(8, 0, 8, 0)
    g.AlternatingRowsDefaultCellStyle.BackColor <- Color.FromArgb(248, 250, 253)
    g.AlternatingRowsDefaultCellStyle.SelectionBackColor <- blueSoft
    g.AllowUserToAddRows <- false
    g.AllowUserToDeleteRows <- false
    g.AllowUserToResizeRows <- false
    g.AllowUserToOrderColumns <- false
    g.ReadOnly <- true
    g.MultiSelect <- false
    g.SelectionMode <- DataGridViewSelectionMode.FullRowSelect
    g.AutoSizeColumnsMode <- DataGridViewAutoSizeColumnsMode.Fill
    g.TabStop <- true

let addColumn (g: DataGridView) (name: string) (header: string) (weight: float) (align: DataGridViewContentAlignment) =
    let c = new DataGridViewTextBoxColumn()
    c.Name <- name
    c.HeaderText <- header
    c.FillWeight <- float32 weight
    c.SortMode <- DataGridViewColumnSortMode.NotSortable
    c.DefaultCellStyle.Alignment <- align
    c.HeaderCell.Style.Alignment <- align
    g.Columns.Add c |> ignore

let left = DataGridViewContentAlignment.MiddleLeft
let right = DataGridViewContentAlignment.MiddleRight
let centre = DataGridViewContentAlignment.MiddleCenter

/// Colours the text of "Passed" / "Failed" / "No grades" cells in the named column.
let colorStatusColumn (g: DataGridView) (columnName: string) =
    g.CellFormatting.Add(fun e ->
        if e.RowIndex >= 0 && g.Columns.[e.ColumnIndex].Name = columnName then
            let color =
                match string e.Value with
                | "Passed" -> success
                | "Failed" -> danger
                | _ -> textMuted
            e.CellStyle.ForeColor <- color
            e.CellStyle.SelectionForeColor <- color
            e.CellStyle.Font <- bodyBold)

let selectedKey (g: DataGridView) : string option =
    if g.SelectedRows.Count = 0 then None else Some(string g.SelectedRows.[0].Cells.[0].Value)

/// Re-selects the row whose first cell equals `key` (falls back to no selection).
let reselect (g: DataGridView) (key: string option) =
    g.ClearSelection()
    match key with
    | None -> ()
    | Some k ->
        let row =
            g.Rows
            |> Seq.cast<DataGridViewRow>
            |> Seq.tryFind (fun r -> string r.Cells.[0].Value = k)
        match row with
        | Some r ->
            r.Selected <- true
            if g.Columns.Count > 0 then
                g.CurrentCell <- r.Cells.[0]
        | None -> ()

// ---- cards ----

type Card =
    { Panel: Panel
      Value: Label
      Caption: Label }

/// A white statistic card with a coloured accent stripe: small title, big value, caption.
let makeCard (title: string) (accent: Color) : Card =
    let p = new Panel()
    p.BackColor <- surface
    p.Dock <- DockStyle.Fill
    p.Margin <- Padding(8)
    p.MinimumSize <- Size(150, 100)
    p.Paint.Add(fun e ->
        use pen = new Pen(border)
        e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1))
    let stripe = new Panel(BackColor = accent, Dock = DockStyle.Left, Width = 5)
    let t = makeLabel (title.ToUpperInvariant()) smallBold textMuted
    t.Location <- Point(20, 14)
    let v = new Label(Font = display, ForeColor = accent, AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent)
    v.Location <- Point(18, 36)
    v.Size <- Size(p.Width - 30, 46)
    v.Anchor <- AnchorStyles.Top ||| AnchorStyles.Left ||| AnchorStyles.Right
    let c = new Label(Font = small, ForeColor = textMuted, AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent)
    c.Location <- Point(20, 84)
    c.Size <- Size(p.Width - 34, 22)
    c.Anchor <- AnchorStyles.Top ||| AnchorStyles.Left ||| AnchorStyles.Right
    addAll p [ stripe; t; v; c ]
    { Panel = p; Value = v; Caption = c }

/// White bordered panel used to group content.
let makeSurface () : Panel =
    let p = new Panel(BackColor = surface, Dock = DockStyle.Fill, Margin = Padding(8))
    p.Paint.Add(fun e ->
        use pen = new Pen(border)
        e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1))
    p

/// Table with fixed rows/columns used to lay screens out predictably.
let makeTable (columns: SizeType * float32 list) (rows: (SizeType * float32) list) : TableLayoutPanel =
    let t = new TableLayoutPanel(Dock = DockStyle.Fill, BackColor = Color.Transparent)
    t.Margin <- Padding(0)
    let colType, colValues = columns
    t.ColumnCount <- colValues.Length
    for v in colValues do
        t.ColumnStyles.Add(ColumnStyle(colType, v)) |> ignore
    t.RowCount <- rows.Length
    for (ty, v) in rows do
        t.RowStyles.Add(RowStyle(ty, v)) |> ignore
    t
