module ValidationTests

open System
open Xunit
open StudentGrades.Core

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData(null)>]
let ``blank id is rejected`` (id: string) =
    Assert.Equal(Error InvalidId, Validation.validateId id)

[<Fact>]
let ``name and id are trimmed`` () =
    Assert.Equal(Ok "Ann", Validation.validateName "  Ann ")
    Assert.Equal(Ok "S1", Validation.validateId " S1 ")

[<Fact>]
let ``blank name and course are rejected`` () =
    Assert.Equal(Error InvalidName, Validation.validateName " ")
    Assert.Equal(Error InvalidCourse, Validation.validateCourse "")

[<Theory>]
[<InlineData(0.0)>]
[<InlineData(50.5)>]
[<InlineData(100.0)>]
let ``scores inside 0-100 are accepted`` (s: float) =
    Assert.Equal(Ok s, Validation.validateScore s)

[<Theory>]
[<InlineData(-0.1)>]
[<InlineData(100.1)>]
[<InlineData(System.Double.NaN)>]
let ``scores outside 0-100 are rejected`` (s: float) =
    Assert.True(Result.isError (Validation.validateScore s))

// ---- length limits and control characters ----

let private text n = String('x', n)

[<Fact>]
let ``text at exactly the limit is accepted and one more is rejected`` () =
    Assert.True((Validation.validateId (text Constants.MaxIdLength)).IsOk)
    Assert.Equal(Error(FieldTooLong("Student ID", Constants.MaxIdLength)), Validation.validateId (text (Constants.MaxIdLength + 1)))
    Assert.True((Validation.validateName (text Constants.MaxNameLength)).IsOk)
    Assert.Equal(Error(FieldTooLong("Student name", Constants.MaxNameLength)), Validation.validateName (text (Constants.MaxNameLength + 1)))
    Assert.True((Validation.validateCourse (text Constants.MaxCourseLength)).IsOk)
    Assert.Equal(Error(FieldTooLong("Course name", Constants.MaxCourseLength)), Validation.validateCourse (text (Constants.MaxCourseLength + 1)))

[<Fact>]
let ``a huge name is rejected`` () =
    Assert.True(Result.isError (Validation.validateName (text 1_000_000)))

[<Fact>]
let ``length is measured after trimming`` () =
    Assert.True((Validation.validateId ("  " + text Constants.MaxIdLength + "  ")).IsOk)

[<Theory>]
[<InlineData("S1\n")>]
[<InlineData("S\n1")>]
[<InlineData("S1\t")>]
[<InlineData("S\r1")>]
[<InlineData("S\u00001")>]
[<InlineData("S\u001B1")>]
[<InlineData("S\u007F1")>]
let ``ids with control characters are rejected`` (id: string) =
    Assert.Equal(Error(InvalidCharacters "Student ID"), Validation.validateId id)

[<Fact>]
let ``names and courses with control characters are rejected`` () =
    Assert.Equal(Error(InvalidCharacters "Student name"), Validation.validateName "Ann\nLee")
    Assert.Equal(Error(InvalidCharacters "Course name"), Validation.validateCourse "Ma\tth")

[<Fact>]
let ``unicode text and punctuation are still allowed`` () =
    Assert.True((Validation.validateName "Amina Khalil - أمينة O'Brien").IsOk)
    Assert.True((Validation.validateId "S-1001/A").IsOk)

// ---- score text parsing ----

[<Theory>]
[<InlineData("87.5", 87.5)>]
[<InlineData("87,5", 87.5)>]
[<InlineData("  92  ", 92.0)>]
[<InlineData("0", 0.0)>]
[<InlineData("100", 100.0)>]
[<InlineData("+50", 50.0)>]
[<InlineData("-5", -5.0)>]
[<InlineData(".5", 0.5)>]
[<InlineData("٩٢", 92.0)>]
[<InlineData("٩٢٫٥", 92.5)>]
let ``parseScore reads decimal numbers written with point or comma`` (input: string, expected: float) =
    Assert.Equal(Ok expected, Validation.parseScore input)

[<Theory>]
[<InlineData("")>]
[<InlineData("   ")>]
[<InlineData("abc")>]
[<InlineData("12abc")>]
[<InlineData("1,234.5")>]
[<InlineData("1.234,5")>]
[<InlineData("1.2.3")>]
[<InlineData("1e2")>]
[<InlineData("NaN")>]
[<InlineData("Infinity")>]
[<InlineData("--5")>]
[<InlineData("8 7")>]
let ``parseScore rejects text that is not a plain number`` (input: string) =
    Assert.Equal(Error(InvalidNumber(input.Trim())), Validation.parseScore input)

[<Fact>]
let ``parseScore rejects null and numbers too large to represent`` () =
    Assert.True(Result.isError (Validation.parseScore null))
    Assert.True(Result.isError (Validation.parseScore (String('9', 400))))

[<Fact>]
let ``parse then validate rejects numbers outside 0-100`` () =
    let check s = Validation.parseScore s |> Result.bind Validation.validateScore
    Assert.Equal(Error(InvalidScore 100.5), check "100,5")
    Assert.Equal(Error(InvalidScore -1.0), check "-1")
    Assert.Equal(Ok 99.99, check "99,99")

// ---- N4: negative zero ----

let private isPositiveZero (v: float) = v = 0.0 && not (Double.IsNegative v)

[<Fact>]
let ``negative zero is normalised to positive zero by validation and parsing`` () =
    Assert.True(isPositiveZero (Validation.validateScore -0.0 |> TestHelpers.ok))
    for text in [ "-0"; "-0.0"; "-0,0"; "+0"; "0"; " -0 "; "-.0" ] do
        Assert.True(isPositiveZero (Validation.parseScore text |> TestHelpers.ok), sprintf "parse '%s'" text)

[<Fact>]
let ``a negative-zero grade is stored and shown as plain 0`` () =
    let base' = [ { Id = "S1"; Name = "A"; Grades = [] } ]
    let added = StudentOps.addGrade Admin "S1" "Art" -0.0 base' |> TestHelpers.ok
    Assert.True(isPositiveZero added.Head.Grades.Head.Score)
    let edited = StudentOps.editGrade Admin "S1" "Art" -0.0 (StudentOps.addGrade Admin "S1" "Art" 50.0 base' |> TestHelpers.ok) |> TestHelpers.ok
    Assert.True(isPositiveZero edited.Head.Grades.Head.Score)
    Assert.Equal("0", StudentGrades.App.Format.score added.Head.Grades.Head.Score)
    Assert.Equal("0", StudentGrades.App.Format.scoreExact added.Head.Grades.Head.Score)

// ---- N5: invisible formatting characters, Arabic text ----

[<Theory>]
[<InlineData("\u200B")>] // zero-width space
[<InlineData("\u2060")>] // word joiner
[<InlineData("\uFEFF")>] // byte-order mark / zero-width no-break space
[<InlineData("\u00AD")>] // soft hyphen
[<InlineData("\u200E")>] // left-to-right mark
[<InlineData("\u200F")>] // right-to-left mark
[<InlineData("\u061C")>] // Arabic letter mark
[<InlineData("\u202A")>] // left-to-right embedding
[<InlineData("\u202B")>] // right-to-left embedding
[<InlineData("\u202C")>] // pop directional formatting
[<InlineData("\u202D")>] // left-to-right override
[<InlineData("\u202E")>] // right-to-left override
[<InlineData("\u2066")>] // isolates
[<InlineData("\u2067")>]
[<InlineData("\u2068")>]
[<InlineData("\u2069")>]
[<InlineData(" ")>] // line separator
[<InlineData(" ")>] // paragraph separator
[<InlineData("\u200C")>] // joiners are never allowed outside Arabic-script words
[<InlineData("\u200D")>]
let ``hidden characters are rejected at the start middle and end of every text field`` (hidden: string) =
    let places (s: string) = [ hidden + s; s + hidden; s.Substring(0, 1) + hidden + s.Substring 1 ]
    for s in places "S1001" do
        Assert.Equal(Error(InvalidCharacters "Student ID"), Validation.validateId s)
    for s in places "Ann Lee" do
        Assert.Equal(Error(InvalidCharacters "Student name"), Validation.validateName s)
    for s in places "Math" do
        Assert.Equal(Error(InvalidCharacters "Course name"), Validation.validateCourse s)
    for s in places "admin" do
        Assert.Equal(Error(InvalidCharacters "Username"), Validation.validateUsername s)

[<Fact>]
let ``a field made only of invisible characters is rejected`` () =
    Assert.Equal(Error(InvalidCharacters "Student ID"), Validation.validateId "\u200B\u200B")
    Assert.Equal(Error(InvalidCharacters "Student name"), Validation.validateName "\u200F")

[<Theory>]
[<InlineData("أمينة خليل")>]                       // أمينة خليل
[<InlineData("محمد عبد الرحمن")>] // محمد عبد الرحمن
[<InlineData("مُحَمَّد")>]                               // with diacritics
[<InlineData("محـمد")>]                                                 // with tatweel
[<InlineData("Ahmed أحمد")>]                                                // mixed Latin and Arabic
[<InlineData("الرياضيات، الفيزياء")>] // with Arabic comma
[<InlineData("می\u200Cخواهم")>]                               // Persian: ZWNJ between letters
[<InlineData("م\u200Dم")>]                                                             // ZWJ between Arabic letters
[<InlineData("مَ\u200Cه")>]                                                       // ZWNJ after a diacritic
let ``normal Arabic text is accepted in names and courses`` (text: string) =
    Assert.True((Validation.validateName text).IsOk, "name")
    Assert.True((Validation.validateCourse text).IsOk, "course")
    Assert.Equal(Ok text, Validation.validateName text) // unchanged, not normalised or stripped

[<Fact>]
let ``arabic indic digits and letters are fine in ids and usernames`` () =
    Assert.True((Validation.validateId "س-١٠٠١").IsOk)
    Assert.True((Validation.validateUsername "مدير").IsOk)

[<Theory>]
[<InlineData("A\u200Cnn")>]                       // joiner inside Latin text
[<InlineData("\u200Cمحمد")>]   // at the start
[<InlineData("محمد\u200C")>]   // at the end
[<InlineData("م\u200C م")>]              // next to a space
[<InlineData("م\u200C1")>]                    // next to a digit
[<InlineData("م\u200CA")>]                    // next to a Latin letter
[<InlineData("م\u200C\u200Cم")>]         // two joiners in a row
[<InlineData("م\u200D")>]
[<InlineData("م\u200Bم")>]               // zero-width SPACE inside Arabic is still rejected
[<InlineData("م\u200Fم")>]               // right-to-left mark inside Arabic is still rejected
let ``joiners and marks are rejected unless they sit between Arabic letters`` (text: string) =
    Assert.Equal(Error(InvalidCharacters "Student name"), Validation.validateName text)

[<Fact>]
let ``joiners are never allowed in ids or usernames even between Arabic letters`` () =
    Assert.Equal(Error(InvalidCharacters "Student ID"), Validation.validateId "م\u200Cه")
    Assert.Equal(Error(InvalidCharacters "Username"), Validation.validateUsername "م\u200Cه")

[<Theory>]
[<InlineData("\u200F87", 87.0)>]
[<InlineData("87\u200E", 87.0)>]
[<InlineData("\u202B92,5\u202C", 92.5)>]
[<InlineData("\u061C87.5", 87.5)>]
[<InlineData("\u200F٩٢\u200F", 92.0)>]
let ``direction marks around a pasted number are ignored`` (input: string, expected: float) =
    Assert.Equal(Ok expected, Validation.parseScore input)

[<Theory>]
[<InlineData("8\u200B7")>]
[<InlineData("\u200B87")>]
[<InlineData("8\u200F7")>]
let ``other hidden characters inside a number are still rejected`` (input: string) =
    Assert.True(Result.isError (Validation.parseScore input))

// ---- N6: username validation ----

[<Fact>]
let ``usernames are required trimmed and limited`` () =
    Assert.Equal(Error InvalidUsername, Validation.validateUsername "")
    Assert.Equal(Error InvalidUsername, Validation.validateUsername "   ")
    Assert.Equal(Error InvalidUsername, Validation.validateUsername null)
    Assert.Equal(Ok "admin", Validation.validateUsername "  admin ")
    Assert.True((Validation.validateUsername (String('u', Constants.MaxUsernameLength))).IsOk)
    Assert.Equal(Error(FieldTooLong("Username", Constants.MaxUsernameLength)), Validation.validateUsername (String('u', Constants.MaxUsernameLength + 1)))
    Assert.Equal(Error(InvalidCharacters "Username"), Validation.validateUsername "ad\nmin")
