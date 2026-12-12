module StatisticsTests

open Xunit
open StudentGrades.Core
open TestHelpers

let private ann = student "S1" "Ann" [ "Math", 80.0; "Art", 60.0 ] // avg 70, pass
let private bob = student "S2" "Bob" [ "Math", 40.0; "Art", 50.0 ] // avg 45, fail
let private cy = student "S3" "Cy" [] // ungraded

[<Fact>]
let ``pass mark constant is 50`` () = Assert.Equal(50.0, Constants.PassMark)

[<Fact>]
let ``student average and no-grade case`` () =
    Assert.Equal(Some 70.0, Statistics.studentAverage ann)
    Assert.Equal(None, Statistics.studentAverage cy)

[<Fact>]
let ``average exactly at pass mark passes`` () =
    Assert.Equal(Some true, Statistics.hasPassed (student "S" "X" [ "A", 50.0 ]))
    Assert.Equal(Some false, Statistics.hasPassed (student "S" "X" [ "A", 49.9 ]))
    Assert.Equal(None, Statistics.hasPassed cy)

[<Fact>]
let ``highest and lowest identify student and course`` () =
    let hi = Statistics.highestGrade [ ann; bob; cy ] |> Option.get
    let lo = Statistics.lowestGrade [ ann; bob; cy ] |> Option.get
    Assert.Equal({ StudentId = "S1"; StudentName = "Ann"; Course = "Math"; Score = 80.0 }, hi)
    Assert.Equal({ StudentId = "S2"; StudentName = "Bob"; Course = "Math"; Score = 40.0 }, lo)

[<Fact>]
let ``ties pick the first entry`` () =
    let a = student "A" "A" [ "X", 90.0 ]
    let b = student "B" "B" [ "X", 90.0 ]
    Assert.Equal("A", (Statistics.highestGrade [ a; b ] |> Option.get).StudentId)
    Assert.Equal("A", (Statistics.lowestGrade [ a; b ] |> Option.get).StudentId)

[<Fact>]
let ``class stats with mixed students`` () =
    let s = Statistics.classStats [ ann; bob; cy ]
    Assert.Equal(3, s.StudentCount)
    Assert.Equal(2, s.GradedCount)
    Assert.Equal(Some 57.5, s.ClassAverage)
    Assert.Equal(1, s.PassedCount)
    Assert.Equal(1, s.FailedCount)
    Assert.Equal(Some 50.0, s.PassRate)
    Assert.Equal(Some 50.0, s.FailRate)

[<Fact>]
let ``empty class has no averages or rates`` () =
    let s = Statistics.classStats []
    Assert.Equal(0, s.StudentCount)
    Assert.Equal(None, s.ClassAverage)
    Assert.Equal(None, s.PassRate)
    Assert.Equal(None, s.Highest)
    Assert.Equal(None, s.Lowest)

[<Fact>]
let ``only ungraded students gives no rates`` () =
    let s = Statistics.classStats [ cy ]
    Assert.Equal(1, s.StudentCount)
    Assert.Equal(0, s.GradedCount)
    Assert.Equal(None, s.PassRate)

[<Fact>]
let ``all pass gives 100 percent`` () =
    let s = Statistics.classStats [ ann; ann ]
    Assert.Equal(Some 100.0, s.PassRate)
    Assert.Equal(Some 0.0, s.FailRate)

[<Fact>]
let ``all fail gives 0 percent pass`` () =
    let s = Statistics.classStats [ bob ]
    Assert.Equal(Some 0.0, s.PassRate)
    Assert.Equal(Some 100.0, s.FailRate)

[<Fact>]
let ``ranking is best first with ungraded last`` () =
    let r = Statistics.ranking [ cy; bob; ann ] |> List.map (fun (rank, s, _) -> rank, s.Id)
    Assert.Equal<(int option * string) list>([ Some 1, "S1"; Some 2, "S2"; None, "S3" ], r)

[<Theory>]
[<InlineData(49.94, false)>]
[<InlineData(49.95, true)>]
[<InlineData(49.96, true)>]
[<InlineData(49.99, true)>]
[<InlineData(50.0, true)>]
[<InlineData(49.9, false)>]
let ``pass decision uses the average rounded to one decimal, as displayed`` (avg: float, expected: bool) =
    Assert.Equal(Some expected, Statistics.hasPassed (student "S" "X" [ "A", avg ]))

[<Fact>]
let ``roundAverage rounds half away from zero to one decimal`` () =
    Assert.Equal(50.0, Statistics.roundAverage 49.96)
    Assert.Equal(49.9, Statistics.roundAverage 49.94)
    Assert.Equal(0.3, Statistics.roundAverage 0.25)
    Assert.Equal(66.7, Statistics.roundAverage (200.0 / 3.0))

[<Fact>]
let ``top and lowest performer ignore ungraded students`` () =
    let top = Statistics.topPerformer [ cy; bob; ann ] |> Option.get
    let low = Statistics.lowestPerformer [ cy; bob; ann ] |> Option.get
    Assert.Equal(("S1", 70.0), ((fst top).Id, snd top))
    Assert.Equal(("S2", 45.0), ((fst low).Id, snd low))
    Assert.Equal(None, Statistics.topPerformer [ cy ])
    Assert.Equal(None, Statistics.lowestPerformer [])

[<Fact>]
let ``ranking shares ranks on ties and puts ungraded last without rank`` () =
    let twin = student "S4" "Dee" [ "Math", 80.0; "Art", 60.0 ] // avg 70, ties with Ann
    let r = Statistics.ranking [ cy; bob; ann; twin ] |> List.map (fun (rank, s, _) -> rank, s.Id)
    Assert.Equal<(int option * string) list>([ Some 1, "S1"; Some 1, "S4"; Some 3, "S2"; None, "S3" ], r)

[<Fact>]
let ``top and lowest performer ties pick the first listed student`` () =
    let a = student "S1" "First" [ "Math", 70.04 ] // rounds to 70.0
    let b = student "S2" "Second" [ "Math", 69.96 ] // also rounds to 70.0
    let lowA = student "S3" "LowFirst" [ "Math", 40.0 ]
    let lowB = student "S4" "LowSecond" [ "Math", 40.0 ]

    let topAB = Statistics.topPerformer [ a; b ] |> Option.get
    let topBA = Statistics.topPerformer [ b; a ] |> Option.get
    Assert.Equal("S1", (fst topAB).Id)
    Assert.Equal(70.0, snd topAB)
    Assert.Equal("S2", (fst topBA).Id)
    Assert.Equal(70.0, snd topBA)

    let lowAB = Statistics.lowestPerformer [ lowA; lowB ] |> Option.get
    let lowBA = Statistics.lowestPerformer [ lowB; lowA ] |> Option.get
    Assert.Equal("S3", (fst lowAB).Id)
    Assert.Equal("S4", (fst lowBA).Id)

[<Fact>]
let ``class stats and ranking invariants hold across seeded random classes`` () =
    let rng = System.Random 202604
    for caseIdx in 1..200 do
        let studentCount = rng.Next(0, 25)
        let students =
            [ for i in 1..studentCount ->
                let gradeCount = if rng.Next(5) = 0 then 0 else rng.Next(1, 7)
                let grades =
                    [ for c in 1..gradeCount ->
                        let score =
                            if rng.Next(4) = 0 then float (rng.Next(0, 101))
                            else System.Math.Round(rng.NextDouble() * 100.0, 2)
                        sprintf "C%d" c, score ]
                student (sprintf "S%d_%d" caseIdx i) (sprintf "Student %d" i) grades ]

        let s = Statistics.classStats students
        Assert.Equal(students.Length, s.StudentCount)
        Assert.Equal(s.GradedCount, s.PassedCount + s.FailedCount)

        if s.GradedCount = 0 then
            Assert.Equal(None, s.ClassAverage)
            Assert.Equal(None, s.PassRate)
            Assert.Equal(None, s.FailRate)
            Assert.Equal(None, s.Highest)
            Assert.Equal(None, s.Lowest)
        else
            Assert.True(s.PassRate.IsSome && s.FailRate.IsSome)
            let passRate = s.PassRate.Value
            let failRate = s.FailRate.Value
            Assert.InRange(System.Math.Abs((passRate + failRate) - 100.0), 0.0, 1e-9)
            Assert.True(s.ClassAverage.IsSome)
            Assert.True(s.Highest.IsSome && s.Lowest.IsSome)
            Assert.True(s.Highest.Value.Score >= s.Lowest.Value.Score)

        let ranked = Statistics.ranking students
        Assert.Equal(students.Length, ranked.Length)
        let gradedRows = ranked |> List.takeWhile (fun (r, _, _) -> r.IsSome)
        let ungradedRows = ranked |> List.skip gradedRows.Length
        Assert.Equal(s.GradedCount, gradedRows.Length)
        Assert.True(ungradedRows |> List.forall (fun (r, st, avg) -> r.IsNone && avg.IsNone && st.Grades.IsEmpty))

        match gradedRows with
        | (Some firstRank, _, _) :: _ -> Assert.Equal(1, firstRank)
        | _ -> ()

        for (r1Opt, _, a1Opt), (r2Opt, _, a2Opt) in List.pairwise gradedRows do
            let r1, a1 = r1Opt.Value, a1Opt.Value
            let r2, a2 = r2Opt.Value, a2Opt.Value
            Assert.True(a1 >= a2, "Ranked averages must be non-increasing")
            Assert.True(r1 <= r2, "Ranks must be non-decreasing")
            Assert.Equal((a1 = a2), (r1 = r2))

// ---- regression: exact decimal ties must round the way the documented rule says ----
// (a plain Math.Round on the binary double mis-rounded e.g. 49.95 stored as 49.94999...)

[<Fact>]
let ``exact decimal ties round half away from zero despite binary representation`` () =
    // (66.07 + 33.83) / 2 is exactly 49.95 -> 50.0 -> Passed, but the double mean is 49.949999999999996
    // and the old rounding showed 49.9 and FAILED the student.
    let s = student "S" "Tie" [ "A", 66.07; "B", 33.83 ]
    Assert.Equal(50.0, Statistics.roundAverage 49.95)
    Assert.Equal(50.0, Statistics.roundAverage (Statistics.studentAverage s).Value)
    Assert.Equal(Some true, Statistics.hasPassed s)
    // exact 25.85 -> 25.9, exact 66.25 -> 66.3, exact 0.05 -> 0.1
    for (scores, shown) in [ [ 71.91; 28.99 ], 50.5; [ 52.87; 47.83 ], 50.4; [ 34.73; 64.57 ], 49.7 ] do
        let st = student "S" "X" (scores |> List.mapi (fun i v -> sprintf "C%d" i, v))
        Assert.Equal(shown, Statistics.roundAverage (Statistics.studentAverage st).Value)

[<Fact>]
let ``displayed average, pass decision and ranking agree on exact ties`` () =
    let tie = student "T" "Tie" [ "A", 66.07; "B", 33.83 ] // exact average 49.95 -> 50.0
    let low = student "L" "Low" [ "A", 49.9 ]
    let ranked = Statistics.ranking [ low; tie ]
    Assert.Equal<string list>([ "T"; "L" ], ranked |> List.map (fun (_, s, _) -> s.Id))
    Assert.Equal(Some 50.0, (Statistics.topPerformer [ low; tie ]) |> Option.map snd)
    Assert.Equal(Some true, Statistics.hasPassed tie)
    Assert.Equal(Some false, Statistics.hasPassed low)

[<Fact>]
let ``rounded average matches exact decimal arithmetic on random classes`` () =
    // Scores are whole hundredths, so the exact average is rational: sum/(100*n). Round it half-up
    // with integers only and compare with the production function.
    let rng = System.Random(20260101)
    let mutable checkedCount = 0
    for _ in 1..20000 do
        let n = rng.Next(1, 7)
        let hundredths = [ for _ in 1..n -> rng.Next(0, 10001) ] // 0.00 .. 100.00
        let grades = hundredths |> List.mapi (fun i h -> sprintf "C%d" i, float h / 100.0)
        let s = student "S" "R" grades
        let total = hundredths |> List.sum |> int64
        let expectedTenths = (2L * total + 10L * int64 n) / (20L * int64 n) // floor(x + 1/2)
        let actual = Statistics.roundAverage (Statistics.studentAverage s).Value
        Assert.True(
            System.Math.Abs(actual * 10.0 - float expectedTenths) < 1e-6,
            sprintf "scores %A: expected %.1f but got %.1f" hundredths (float expectedTenths / 10.0) actual
        )
        Assert.Equal(Some(float expectedTenths / 10.0 >= 50.0), Statistics.hasPassed s)
        checkedCount <- checkedCount + 1
    Assert.Equal(20000, checkedCount)
