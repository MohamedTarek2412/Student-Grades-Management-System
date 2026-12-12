namespace StudentGrades.Core

/// A single grade together with who earned it (used for highest/lowest reporting).
type GradeEntry =
    { StudentId: string
      StudentName: string
      Course: string
      Score: float }

type ClassStats =
    { StudentCount: int
      /// Students with at least one grade; only these count towards averages and rates.
      GradedCount: int
      /// Mean of the graded students' averages.
      ClassAverage: float option
      PassedCount: int
      FailedCount: int
      /// Percentages (0-100) of graded students.
      PassRate: float option
      FailRate: float option
      Highest: GradeEntry option
      Lowest: GradeEntry option }

/// Pure calculations. Students without grades are excluded from averages and rates.
module Statistics =

    let studentAverage (student: Student) : float option =
        match student.Grades with
        | [] -> None
        | grades -> Some(grades |> List.averageBy (fun g -> g.Score))

    /// Averages are shown with one decimal place, so the pass/fail decision, rankings and
    /// the displayed value must all use the SAME rounded number (half away from zero).
    ///
    /// The rounding is done on a decimal: converting a double to decimal keeps its 15 significant
    /// digits, so an exact tie such as (50.1 + 49.8) / 2 = 49.95 (stored as 49.9499999999999957...)
    /// is seen as the tie it is. Rounding the raw double would wrongly give 49.9 and a FAIL.
    let roundAverage (average: float) : float =
        float (System.Math.Round(decimal average, 1, System.MidpointRounding.AwayFromZero))

    /// Some true = passed, Some false = failed, None = no grades yet.
    /// Decided on the rounded average, i.e. exactly what the user sees (49.96 shows as 50.0 and passes).
    let hasPassed (student: Student) : bool option =
        studentAverage student |> Option.map (fun avg -> roundAverage avg >= Constants.PassMark)

    let private allEntries (students: Student list) : GradeEntry list =
        [ for s in students do
              for g in s.Grades ->
                  { StudentId = s.Id
                    StudentName = s.Name
                    Course = g.Course
                    Score = g.Score } ]

    /// First entry wins on ties.
    let highestGrade (students: Student list) : GradeEntry option =
        match allEntries students with
        | [] -> None
        | entries -> Some(entries |> List.reduce (fun a b -> if b.Score > a.Score then b else a))

    let lowestGrade (students: Student list) : GradeEntry option =
        match allEntries students with
        | [] -> None
        | entries -> Some(entries |> List.reduce (fun a b -> if b.Score < a.Score then b else a))

    let classStats (students: Student list) : ClassStats =
        let results = students |> List.choose hasPassed
        let averages = students |> List.choose studentAverage
        let graded = results.Length
        let passed = results |> List.filter id |> List.length
        let failed = graded - passed
        let pct n =
            if graded = 0 then None else Some(float n * 100.0 / float graded)

        { StudentCount = students.Length
          GradedCount = graded
          ClassAverage = if averages.IsEmpty then None else Some(List.average averages)
          PassedCount = passed
          FailedCount = failed
          PassRate = pct passed
          FailRate = pct failed
          Highest = highestGrade students
          Lowest = lowestGrade students }


    let private gradedWithAverage (students: Student list) : (Student * float) list =
        students |> List.choose (fun s -> studentAverage s |> Option.map (fun a -> s, roundAverage a))

    /// Graded student with the highest average (first one on ties).
    let topPerformer (students: Student list) : (Student * float) option =
        match gradedWithAverage students with
        | [] -> None
        | xs -> Some(xs |> List.reduce (fun a b -> if snd b > snd a then b else a))

    /// Graded student with the lowest average (first one on ties).
    let lowestPerformer (students: Student list) : (Student * float) option =
        match gradedWithAverage students with
        | [] -> None
        | xs -> Some(xs |> List.reduce (fun a b -> if snd b < snd a then b else a))

    /// Ranking table. Students with equal averages share a rank (1, 2, 2, 4...).
    /// Ungraded students are listed last with no rank.
    let ranking (students: Student list) : (int option * Student * float option) list =
        let graded = gradedWithAverage students |> List.sortByDescending snd
        let ranked =
            graded
            |> List.map (fun (s, a) ->
                let rank = 1 + (graded |> List.filter (fun (_, b) -> b > a) |> List.length)
                Some rank, s, Some a)
        let ungraded =
            students
            |> List.filter (fun s -> s.Grades.IsEmpty)
            |> List.map (fun s -> None, s, None)
        ranked @ ungraded
