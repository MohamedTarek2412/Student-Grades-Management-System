module StudentGrades.App.ReportsView

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

/// Read-only reports: extremes, top/lowest performer, class statistics and the full ranking.
let create (state: AppState) : View =
    let root = new Panel(Dock = DockStyle.Fill, BackColor = background, Padding = Padding(20))

    let highest = makeCard "Highest grade" success
    let lowest = makeCard "Lowest grade" danger
    let top = makeCard "Top performer" blue
    let bottom = makeCard "Lowest performer" amber
    let cards = makeTable (SizeType.Percent, [ 25.0f; 25.0f; 25.0f; 25.0f ]) [ SizeType.Percent, 100.0f ]
    cards.Controls.Add(highest.Panel, 0, 0)
    cards.Controls.Add(lowest.Panel, 1, 0)
    cards.Controls.Add(top.Panel, 2, 0)
    cards.Controls.Add(bottom.Panel, 3, 0)

    let statsGrid = new DataGridView()
    styleGrid statsGrid
    addColumn statsGrid "Metric" "Class statistics" 60.0 left
    addColumn statsGrid "Value" "Value" 40.0 right
    statsGrid.DefaultCellStyle.SelectionBackColor <- surface
    statsGrid.AlternatingRowsDefaultCellStyle.SelectionBackColor <- Color.FromArgb(248, 250, 253)

    let rankGrid = new DataGridView()
    styleGrid rankGrid
    addColumn rankGrid "Rank" "Rank" 10.0 centre
    addColumn rankGrid "Id" "ID" 16.0 left
    addColumn rankGrid "Name" "Name" 38.0 left
    addColumn rankGrid "Average" "Average" 16.0 right
    addColumn rankGrid "Status" "Status" 20.0 left
    colorStatusColumn rankGrid "Status"

    let statsHolder = makeSurface ()
    statsHolder.Controls.Add statsGrid
    let rankHolder = makeSurface ()
    rankHolder.Controls.Add rankGrid

    let lower = makeTable (SizeType.Percent, [ 36.0f; 64.0f ]) [ SizeType.Percent, 100.0f ]
    lower.Controls.Add(statsHolder, 0, 0)
    lower.Controls.Add(rankHolder, 1, 0)

    let layout = makeTable (SizeType.Percent, [ 100.0f ]) [ SizeType.Absolute, 140.0f; SizeType.Percent, 100.0f ]
    layout.Controls.Add(cards, 0, 0)
    layout.Controls.Add(lower, 0, 1)
    root.Controls.Add layout

    let performerCard (card: Card) (p: (Student * float) option) =
        match p with
        | Some(s, a) ->
            card.Value.Text <- Format.average (Some a)
            card.Caption.Text <- sprintf "%s (%s)" s.Name s.Id
        | None ->
            card.Value.Text <- "—"
            card.Caption.Text <- "No graded students yet"

    let reload () =
        let s = state.Stats()
        let hi, hiWho = Format.entry s.Highest
        let lo, loWho = Format.entry s.Lowest
        highest.Value.Text <- hi
        highest.Caption.Text <- hiWho
        lowest.Value.Text <- lo
        lowest.Caption.Text <- loWho
        performerCard top (state.TopPerformer())
        performerCard bottom (state.LowestPerformer())

        statsGrid.Rows.Clear()
        let row (k: string) (v: string) = statsGrid.Rows.Add([| box k; box v |]) |> ignore
        row "Total students" (string s.StudentCount)
        row "Students with grades" (string s.GradedCount)
        row "Class average" (Format.average s.ClassAverage)
        row "Passed" (string s.PassedCount)
        row "Failed" (string s.FailedCount)
        row "Pass rate" (Format.percent s.PassRate)
        row "Fail rate" (Format.percent s.FailRate)
        row "Pass mark" (sprintf "%g" Constants.PassMark)
        statsGrid.ClearSelection()

        rankGrid.Rows.Clear()
        for (rank, st, avg) in state.Ranking() do
            let rankText =
                match rank with
                | Some r -> string r
                | None -> "—"
            rankGrid.Rows.Add([| box rankText; box st.Id; box st.Name; box (Format.average avg); box (Format.studentStatus st) |])
            |> ignore
        rankGrid.ClearSelection()

    { Root = root; Reload = reload }
