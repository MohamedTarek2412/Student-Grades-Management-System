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
