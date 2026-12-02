namespace StudentGrades.Core

type Role =
    | Admin
    | Viewer

type CourseGrade = { Course: string; Score: float }

type Student =
    { Id: string
      Name: string
      Grades: CourseGrade list }

type User =
    { Username: string
      PasswordHash: string
      Salt: string
      Role: Role }

type AppError =
    | Unauthorized
    | DuplicateId of string
    | NotFound of string
    | InvalidId
    | InvalidName
    | InvalidUsername
    | InvalidScore of float
    | InvalidCourse
    | DuplicateCourse of string
    | InvalidCredentials
    /// Text field is longer than its limit: (field name, maximum length).
    | FieldTooLong of field: string * maxLength: int
    /// Text field contains control characters (newlines, tabs, NUL ...).
    | InvalidCharacters of field: string
    /// Score text could not be read as a number.
    | InvalidNumber of text: string

/// Actions that can be authorized per role.
type Permission =
    | ViewStudents
    | ViewReports
    | ManageStudents
    | ManageGrades

/// Assumption (see design): pass mark for a student's average.
module Constants =
    [<Literal>]
    let PassMark = 50.0
    [<Literal>]
    let MinScore = 0.0
    [<Literal>]
    let MaxScore = 100.0
    /// Input length limits (characters, after trimming).
    [<Literal>]
    let MaxIdLength = 20
    [<Literal>]
    let MaxNameLength = 100
    [<Literal>]
    let MaxCourseLength = 60
    [<Literal>]
    let MaxUsernameLength = 64
    [<Literal>]
    let MaxPasswordLength = 128

/// The single definition of "same key" for student IDs, course names and usernames:
/// case-insensitive ordinal comparison. Everything (Core, Data, App) uses this.
module Keys =
    let comparer = System.StringComparer.OrdinalIgnoreCase
    let same (a: string) (b: string) : bool = comparer.Equals(a, b)

    let hasDuplicates (keys: string list) : bool =
        System.Collections.Generic.HashSet<string>(keys, comparer).Count <> keys.Length

/// Minimal `result { }` computation expression so validation chains read top-to-bottom.
[<AutoOpen>]
module ResultBuilder =
    type ResultBuilder() =
        member _.Bind(x: Result<'a, 'e>, f: 'a -> Result<'b, 'e>) = Result.bind f x
        member _.Return(x: 'a) : Result<'a, 'e> = Ok x
        member _.ReturnFrom(x: Result<'a, 'e>) = x
        member _.Zero() : Result<unit, 'e> = Ok()
        member _.Delay(f: unit -> Result<'a, 'e>) = f ()
        member _.Combine(a: Result<unit, 'e>, b: Result<'a, 'e>) = Result.bind (fun () -> b) a

    let result = ResultBuilder()
