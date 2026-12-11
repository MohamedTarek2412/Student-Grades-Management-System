namespace StudentGrades.App

open StudentGrades.Core

/// Display-only formatting. Averages are shown through `Statistics.roundAverage`, the same
/// rounding the pass/fail decision uses, so what is displayed always agrees with the result.
module Format =

    let average (v: float option) : string =
        match v with
        | Some a -> (Statistics.roundAverage a).ToString("0.0")
        | None -> "—"

    let percent (v: float option) : string =
        match v with
        | Some p -> p.ToString("0.0") + "%"
        | None -> "—"

    /// Compact text for tables and cards (at most 2 decimals) - for DISPLAY only.
    let score (x: float) : string = x.ToString("0.##")

    /// Text for EDITING a score: the shortest text that reads back as exactly the same number, so
    /// opening an edit dialog and saving without changes can never alter the stored value.
    /// (Very small values would be shown in exponent notation, which score input rejects, so
    /// those use a plain decimal form.)
    let scoreExact (x: float) : string =
        let text = x.ToString("R", System.Globalization.CultureInfo.CurrentCulture)
        if text.Contains 'E' then x.ToString("0.####################", System.Globalization.CultureInfo.CurrentCulture) else text

    let status (passed: bool option) : string =
        match passed with
        | Some true -> "Passed"
        | Some false -> "Failed"
        | None -> "No grades"

    let studentStatus (s: Student) : string = status (Statistics.hasPassed s)

    let entry (e: GradeEntry option) : string * string =
        match e with
        | Some g -> score g.Score, sprintf "%s — %s" g.StudentName g.Course
        | None -> "—", "No grades recorded yet"
