module StudentGrades.App.DashboardView

open System.Drawing
open System.Windows.Forms
open StudentGrades.Core
open StudentGrades.App.Theme

let create (state: AppState) : View =
    let root = new Panel(Dock = DockStyle.Fill, BackColor = background, Padding = Padding(20))

    let total = makeCard "Total students" blue
    let passed = makeCard "Passed students" success
    let failed = makeCard "Failed students" danger
    let average = makeCard "Class average" navy
    let passRate = makeCard "Pass rate" success
    let failRate = makeCard "Fail rate" danger

    let cards = makeTable (SizeType.Percent, [ 33.34f; 33.33f; 33.33f ]) [ SizeType.Percent, 50.0f; SizeType.Percent, 50.0f ]
    cards.Controls.Add(total.Panel, 0, 0)
    cards.Controls.Add(passed.Panel, 1, 0)
    cards.Controls.Add(failed.Panel, 2, 0)
    cards.Controls.Add(average.Panel, 0, 1)
    cards.Controls.Add(passRate.Panel, 1, 1)
    cards.Controls.Add(failRate.Panel, 2, 1)

    // class snapshot panel
    let snapshot = makeSurface ()
    snapshot.Padding <- Padding(24, 18, 24, 18)
    let snapTitle = makeLabel "Class snapshot" heading textDark
    snapTitle.Location <- Point(22, 16)
    let lines =
        [ for i in 0..4 ->
              let l = makeLabel "" body textDark
              l.Location <- Point(24, 66 + i * 30)
              l ]
    addAll snapshot (snapTitle :: (lines |> List.map (fun l -> l :> Control)))

    let layout = makeTable (SizeType.Percent, [ 100.0f ]) [ SizeType.Absolute, 270.0f; SizeType.Percent, 100.0f ]
    layout.Controls.Add(cards, 0, 0)
    layout.Controls.Add(snapshot, 0, 1)
    root.Controls.Add layout

    let reload () =
        let s = state.Stats()
        total.Value.Text <- string s.StudentCount
        total.Caption.Text <- sprintf "%d graded, %d without grades" s.GradedCount (s.StudentCount - s.GradedCount)
        passed.Value.Text <- string s.PassedCount
        passed.Caption.Text <- sprintf "Average of %g or higher" Constants.PassMark
        failed.Value.Text <- string s.FailedCount
        failed.Caption.Text <- sprintf "Average below %g" Constants.PassMark
        average.Value.Text <- Format.average s.ClassAverage
        average.Caption.Text <- "Across graded students"
        passRate.Value.Text <- Format.percent s.PassRate
        passRate.Caption.Text <- "Of graded students"
        failRate.Value.Text <- Format.percent s.FailRate
        failRate.Caption.Text <- "Of graded students"

        let hi, hiWho = Format.entry s.Highest
        let lo, loWho = Format.entry s.Lowest
        let top =
            match state.TopPerformer() with
            | Some(st, a) -> sprintf "%s (average %s)" st.Name (Format.average (Some a))
            | None -> "—"
        let text =
            [ sprintf "Highest grade:   %s   %s" hi (if s.Highest.IsSome then hiWho else "")
              sprintf "Lowest grade:   %s   %s" lo (if s.Lowest.IsSome then loWho else "")
              sprintf "Top performer:   %s" top
              sprintf "Students without grades:   %d" (s.StudentCount - s.GradedCount)
              sprintf "Pass mark:   %g (student average)" Constants.PassMark ]
        List.iter2 (fun (l: Label) (t: string) -> l.Text <- t) lines text

    { Root = root; Reload = reload }
