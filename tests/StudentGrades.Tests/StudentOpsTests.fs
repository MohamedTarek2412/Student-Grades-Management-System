module StudentOpsTests

open Xunit
open StudentGrades.Core
open TestHelpers

let private base' = [ student "S1" "Ann" [ "Math", 80.0 ]; student "S2" "Bob" [] ]

[<Fact>]
let ``addStudent appends a student with no grades`` () =
    let r = StudentOps.addStudent Admin " S3 " " Cy " base' |> ok
    Assert.Equal(3, r.Length)
    Assert.Equal({ Id = "S3"; Name = "Cy"; Grades = [] }, List.last r)

[<Fact>]
let ``addStudent rejects duplicate id case-insensitively`` () =
    Assert.Equal(Error(DuplicateId "s1"), StudentOps.addStudent Admin "s1" "X" base')

[<Fact>]
let ``addStudent rejects blank name or id`` () =
    Assert.Equal(Error InvalidName, StudentOps.addStudent Admin "S9" "" base')
    Assert.Equal(Error InvalidId, StudentOps.addStudent Admin "" "X" base')

[<Fact>]
let ``viewer cannot modify anything`` () =
    Assert.Equal(Error Unauthorized, StudentOps.addStudent Viewer "S9" "X" base')
    Assert.Equal(Error Unauthorized, StudentOps.editStudent Viewer "S1" "S1" "Y" base')
    Assert.Equal(Error Unauthorized, StudentOps.removeStudent Viewer "S1" base')
    Assert.Equal(Error Unauthorized, StudentOps.addGrade Viewer "S1" "Art" 70.0 base')
    Assert.Equal(Error Unauthorized, StudentOps.editGrade Viewer "S1" "Math" 70.0 base')
    Assert.Equal(Error Unauthorized, StudentOps.removeGrade Viewer "S1" "Math" base')

[<Fact>]
let ``editStudent changes name and keeps grades`` () =
    let r = StudentOps.editStudent Admin "S1" "S1" "Anna" base' |> ok
    Assert.Equal("Anna", r.[0].Name)
    Assert.Equal(1, r.[0].Grades.Length)

[<Fact>]
let ``editStudent can change id but not to an existing one`` () =
    let r = StudentOps.editStudent Admin "S1" "S10" "Ann" base' |> ok
    Assert.Equal("S10", r.[0].Id)
    Assert.Equal(Error(DuplicateId "S2"), StudentOps.editStudent Admin "S1" "S2" "Ann" base')

[<Fact>]
let ``editStudent allows an ID change that differs only by case`` () =
    let r = StudentOps.editStudent Admin "S1" "s1" "Ann" base' |> ok
    Assert.Equal("s1", r.[0].Id)
    Assert.Equal(2, r.Length)

[<Fact>]
let ``editStudent and removeStudent report unknown ids`` () =
    Assert.Equal(Error(NotFound "S9"), StudentOps.editStudent Admin "S9" "S9" "X" base')
    Assert.Equal(Error(NotFound "S9"), StudentOps.removeStudent Admin "S9" base')

[<Fact>]
let ``removeStudent removes only that student`` () =
    let r = StudentOps.removeStudent Admin "S1" base' |> ok
    Assert.Equal<string list>([ "S2" ], r |> List.map (fun s -> s.Id))

[<Fact>]
let ``operations do not mutate the original list`` () =
    let before = base'
    StudentOps.removeStudent Admin "S1" base' |> ignore
    StudentOps.addGrade Admin "S2" "Art" 60.0 base' |> ignore
    Assert.Equal<Student list>(before, base')

[<Fact>]
let ``addGrade adds a grade`` () =
    let r = StudentOps.addGrade Admin "S2" "Art" 60.0 base' |> ok
    Assert.Equal<CourseGrade list>([ { Course = "Art"; Score = 60.0 } ], r.[1].Grades)

[<Fact>]
let ``addGrade validates score course and duplicates`` () =
    Assert.Equal(Error(InvalidScore 101.0), StudentOps.addGrade Admin "S1" "Art" 101.0 base')
    Assert.Equal(Error InvalidCourse, StudentOps.addGrade Admin "S1" " " 50.0 base')
    Assert.Equal(Error(DuplicateCourse "math"), StudentOps.addGrade Admin "S1" "math" 50.0 base')
    Assert.Equal(Error(NotFound "S9"), StudentOps.addGrade Admin "S9" "Art" 50.0 base')

[<Fact>]
let ``editGrade updates only the matching course`` () =
    let start = StudentOps.addGrade Admin "S1" "Art" 60.0 base' |> ok
    let r = StudentOps.editGrade Admin "S1" "MATH" 95.0 start |> ok
    Assert.Equal<CourseGrade list>([ { Course = "Math"; Score = 95.0 }; { Course = "Art"; Score = 60.0 } ], r.[0].Grades)

[<Fact>]
let ``editGrade and removeGrade report missing course and bad score`` () =
    Assert.Equal(Error(NotFound "Art"), StudentOps.editGrade Admin "S1" "Art" 50.0 base')
    Assert.Equal(Error(NotFound "Art"), StudentOps.removeGrade Admin "S1" "Art" base')
    Assert.Equal(Error(InvalidScore -5.0), StudentOps.editGrade Admin "S1" "Math" -5.0 base')

[<Fact>]
let ``removeGrade removes the grade`` () =
    let r = StudentOps.removeGrade Admin "S1" "Math" base' |> ok
    Assert.Empty(r.[0].Grades)

[<Theory>]
[<InlineData("ann", "S1")>]
[<InlineData("S2", "S2")>]
[<InlineData("  bO ", "S2")>]
[<InlineData("s", "S1,S2")>]
[<InlineData("", "S1,S2")>]
[<InlineData(null, "S1,S2")>]
[<InlineData("zzz", "")>]
let ``search matches id or name ignoring case`` (query: string, expected: string) =
    let found = StudentOps.search query base' |> List.map (fun s -> s.Id) |> String.concat ","
    Assert.Equal(expected, found)

[<Fact>]
let ``search treats regex characters as literal text`` () =
    let students = [ student "S[1]" "Ann.*" []; student "S1" "Ann" [] ]
    Assert.Equal<string list>([ "S[1]" ], StudentOps.search "[1]" students |> List.map (fun s -> s.Id))
    Assert.Equal<string list>([ "S[1]" ], StudentOps.search ".*" students |> List.map (fun s -> s.Id))

[<Fact>]
let ``seeded operation sequence keeps IDs unique and source list unchanged`` () =
    let random = System.Random(7319)
    let source = base'
    let mutable current = source
    for i in 1 .. 250 do
        let id = sprintf "R%d" (random.Next(0, 30))
        let next =
            match random.Next(4) with
            | 0 -> StudentOps.addStudent Admin id (sprintf "Name%d" i) current
            | 1 -> StudentOps.removeStudent Admin id current
            | 2 -> StudentOps.editStudent Admin id (sprintf "E%d" i) (sprintf "Name%d" i) current
            | _ -> StudentOps.addGrade Admin id (sprintf "Course%d" (random.Next(0, 10))) (float (random.Next(0, 101))) current
        match next with
        | Ok updated -> current <- updated
        | Error _ -> ()
        Assert.False(Keys.hasDuplicates (current |> List.map (fun s -> s.Id)))
        Assert.Equal<Student list>(base', source)

[<Fact>]
let ``one case-insensitive definition of "same key" is shared`` () =
    Assert.True(Keys.same "S1" "s1")
    Assert.False(Keys.same "S1" "S2")
    Assert.True(Keys.hasDuplicates [ "Math"; "art"; "MATH" ])
    Assert.False(Keys.hasDuplicates [ "Math"; "Art" ])
    Assert.False(Keys.hasDuplicates [])

[<Fact>]
let ``control characters and long text are rejected by the operations`` () =
    Assert.Equal(Error(InvalidCharacters "Student ID"), StudentOps.addStudent Admin "S9
" "X" base')
    Assert.Equal(Error(FieldTooLong("Student name", Constants.MaxNameLength)), StudentOps.addStudent Admin "S9" (System.String('n', 101)) base')
    Assert.Equal(Error(FieldTooLong("Course name", Constants.MaxCourseLength)), StudentOps.addGrade Admin "S1" (System.String('c', 61)) 50.0 base')
