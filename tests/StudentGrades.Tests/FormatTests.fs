module FormatTests

open System
open System.Globalization
open Xunit
open StudentGrades.Core
open StudentGrades.App
open TestHelpers

let private withCulture (name: string) (f: unit -> unit) =
    let saved = CultureInfo.CurrentCulture
    try
        CultureInfo.CurrentCulture <- CultureInfo.GetCultureInfo name
        f ()
    finally
        CultureInfo.CurrentCulture <- saved

let private cultures = [ "en-US"; "de-DE"; "fr-FR"; "ar-EG"; "tr-TR"; "ru-RU"; "invariant" ]

[<Fact>]
let ``displayed average and Passed-Failed status always agree around the pass mark`` () =
    for culture in cultures do
        withCulture (if culture = "invariant" then "" else culture) (fun () ->
            for i in 49_800 .. 50_200 do
                let avg = float i / 1000.0
                let shown = Format.average (Some avg)
                let shownValue = Double.Parse(shown, NumberStyles.Float, CultureInfo.CurrentCulture)
                let passed = Statistics.hasPassed (student "S" "X" [ "A", avg ])
                Assert.True(
                    (shownValue >= Constants.PassMark) = (passed = Some true),
                    sprintf "[%s] average %f shown as %s but status %A" culture avg shown passed
                ))

[<Fact>]
let ``49.96 is shown as 50.0 and passes`` () =
    withCulture "" (fun () ->
        Assert.Equal("50.0", Format.average (Some 49.96))
        Assert.Equal("Passed", Format.studentStatus (student "S" "X" [ "A", 49.96 ]))
        Assert.Equal("49.9", Format.average (Some 49.94))
        Assert.Equal("Failed", Format.studentStatus (student "S" "X" [ "A", 49.94 ])))

[<Fact>]
let ``a score shown in any culture can be typed back in unchanged`` () =
    for culture in cultures do
        withCulture (if culture = "invariant" then "" else culture) (fun () ->
            for score in [ 0.0; 7.5; 87.35; 92.0; 99.99; 100.0 ] do
                let text = Format.score score
                Assert.Equal(Ok score, Validation.parseScore text))

[<Fact>]
let ``both decimal separators give the same score in every culture`` () =
    for culture in cultures do
        withCulture (if culture = "invariant" then "" else culture) (fun () ->
            Assert.Equal(Ok 87.5, Validation.parseScore "87.5")
            Assert.Equal(Ok 87.5, Validation.parseScore "87,5")
            Assert.True(Result.isError (Validation.parseScore "1,234.5")))

[<Fact>]
let ``percent and missing values are formatted`` () =
    withCulture "" (fun () ->
        Assert.Equal("71.4%", Format.percent (Some 71.428571))
        Assert.Equal("—", Format.percent None)
        Assert.Equal("—", Format.average None)
        Assert.Equal("No grades", Format.status None)
        Assert.Equal("No grades", Format.studentStatus (student "S0" "NoGrades" [])))

[<Fact>]
let ``entry formats present and missing grade entries`` () =
    withCulture "" (fun () ->
        Assert.Equal(("—", "No grades recorded yet"), Format.entry None)
        let entry = { StudentId = "S1"; StudentName = "Nour Ibrahim"; Course = "Programming"; Score = 100.0 }
        Assert.Equal(("100", "Nour Ibrahim — Programming"), Format.entry (Some entry))
        let fractional = { entry with Score = 87.456 }
        Assert.Equal(("87.46", "Nour Ibrahim — Programming"), Format.entry (Some fractional)))
    withCulture "de-DE" (fun () ->
        let fractional = { StudentId = "S1"; StudentName = "Nour Ibrahim"; Course = "Programming"; Score = 87.456 }
        Assert.Equal(("87,46", "Nour Ibrahim — Programming"), Format.entry (Some fractional)))

// ---- N3: exact text for editing ----

[<Fact>]
let ``display text rounds but edit text keeps the exact stored score`` () =
    withCulture "" (fun () ->
        Assert.Equal("87.46", Format.score 87.456)         // what tables show (rounded)
        Assert.Equal("87.456", Format.scoreExact 87.456)   // what the edit box is filled with
        Assert.Equal("87.5", Format.scoreExact 87.5)
        Assert.Equal("100", Format.scoreExact 100.0)
        Assert.Equal("0", Format.scoreExact 0.0))

[<Fact>]
let ``edit text reads back as exactly the same number in every culture`` () =
    let samples =
        [ 87.456; 0.1 + 0.2; 99.99999999999999; 33.333333333333336; 49.995; 0.000001; 1.5e-7; 1e-20
          0.0; 100.0; 7.0; 87.35; 12.345678901234567 ]
    for culture in cultures do
        withCulture (if culture = "invariant" then "" else culture) (fun () ->
            for x in samples do
                let text = Format.scoreExact x
                Assert.DoesNotContain("E", text)
                Assert.True(Validation.parseScore text = Ok x, sprintf "[%s] %.17g -> '%s'" culture x text))

[<Fact>]
let ``edit text round-trips ten thousand random scores`` () =
    let rng = Random 12345
    for culture in [ "en-US"; "de-DE"; "ar-EG" ] do
        withCulture culture (fun () ->
            for _ in 1..10_000 do
                let x = rng.NextDouble() * 100.0
                if x > 0.0001 then
                    Assert.True(Validation.parseScore (Format.scoreExact x) = Ok x, sprintf "[%s] %.17g" culture x))

[<Fact>]
let ``exact tie average is displayed as 50.0 and shown as Passed on screen`` () =
    // (66.07 + 33.83) / 2 is exactly 49.95. The screen must say 50.0 AND Passed, never 49.9 / Failed.
    let s = student "S1" "Tie" [ "A", 66.07; "B", 33.83 ]
    let avg = (Statistics.studentAverage s).Value
    Assert.Equal("50.0", Format.average (Some avg))
    Assert.Equal(Some true, Statistics.hasPassed s)
    Assert.Equal(Format.status (Some true), Format.studentStatus s)
