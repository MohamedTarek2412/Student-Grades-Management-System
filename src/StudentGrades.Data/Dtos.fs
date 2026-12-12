namespace StudentGrades.Data

open StudentGrades.Core

/// Primitive-only shapes used for JSON. System.Text.Json handles records of strings,
/// floats and arrays reliably; F# unions/options are kept out of the file format.
module Dtos =

    type GradeDto = { Course: string; Score: float }

    type StudentDto =
        { Id: string
          Name: string
          Grades: GradeDto[] }

    type UserDto =
        { Username: string
          PasswordHash: string
          Salt: string
          Role: string }

    /// Wrapper objects (instead of bare arrays) leave room to add fields later.
    type StudentFile = { Students: StudentDto[] }
    type UserFile = { Users: UserDto[] }

    // ---- domain -> dto ----

    let ofStudent (s: Student) : StudentDto =
        { Id = s.Id
          Name = s.Name
          Grades =
            s.Grades
            |> List.map (fun g -> { Course = g.Course; Score = g.Score })
            |> Array.ofList }

    let ofUser (u: User) : UserDto =
        { Username = u.Username
          PasswordHash = u.PasswordHash
          Salt = u.Salt
          Role = string u.Role }

    // ---- dto -> domain (reuses Core validation, so hand-edited files cannot break invariants) ----

    let private fmt (r: Result<'a, AppError>) : Result<'a, string> = r |> Result.mapError (sprintf "%A")

    let private traverse (f: 'a -> Result<'b, string>) (items: 'a list) : Result<'b list, string> =
        let step acc x =
            result {
                let! done' = acc
                let! y = f x
                return y :: done'
            }
        items |> List.fold step (Ok []) |> Result.map List.rev

    // JSON allows `null` array elements; a record read from them is null at runtime, so every
    // element is checked before its fields are touched.
    let private toGrade (g: GradeDto) : Result<CourseGrade, string> =
        if isNull (box g) then
            Error "A grade entry is null"
        else
            result {
                let! course = Validation.validateCourse g.Course |> fmt
                let! score = Validation.validateScore g.Score |> fmt
                return { Course = course; Score = score }
            }

    let toStudent (dto: StudentDto) : Result<Student, string> =
        if isNull (box dto) then
            Error "A student entry is null"
        else
            result {
                let! id = Validation.validateId dto.Id |> fmt
                let! name = Validation.validateName dto.Name |> fmt
                let! grades = dto.Grades |> Option.ofObj |> Option.defaultValue [||] |> List.ofArray |> traverse toGrade
                if Keys.hasDuplicates (grades |> List.map (fun g -> g.Course)) then
                    return! Error(sprintf "Student %s has duplicate courses" id)
                else
                    return { Id = id; Name = name; Grades = grades }
            }

    let toStudents (file: StudentFile) : Result<Student list, string> =
        if obj.ReferenceEquals(file, null) || isNull (box file.Students) then
            Error "Missing 'Students' list"
        else
            result {
                let! students = file.Students |> List.ofArray |> traverse toStudent
                if Keys.hasDuplicates (students |> List.map (fun s -> s.Id)) then
                    return! Error "Duplicate student IDs"
                else
                    return students
            }

    let private parseRole (s: string) : Result<Role, string> =
        match s with
        | "Admin" -> Ok Admin
        | "Viewer" -> Ok Viewer
        | other -> Error(sprintf "Unknown role '%s'" other)

    let toUser (dto: UserDto) : Result<User, string> =
        if isNull (box dto) then
            Error "A user entry is null"
        else
            result {
                let! username =
                    Validation.validateUsername dto.Username
                    |> fmt
                    |> Result.mapError (sprintf "Invalid username: %s")
                do! Auth.checkStored dto.PasswordHash dto.Salt |> Result.mapError (sprintf "User '%s': %s" username)
                let! role = parseRole dto.Role |> Result.mapError (sprintf "User '%s': %s" username)
                return
                    { Username = username
                      PasswordHash = dto.PasswordHash
                      Salt = dto.Salt
                      Role = role }
            }

    let toUsers (file: UserFile) : Result<User list, string> =
        if obj.ReferenceEquals(file, null) || isNull (box file.Users) then
            Error "Missing 'Users' list"
        else
            result {
                let! users = file.Users |> List.ofArray |> traverse toUser
                if users.IsEmpty then
                    return! Error "The file contains no user accounts, so nobody could sign in"
                elif Keys.hasDuplicates (users |> List.map (fun u -> u.Username)) then
                    return! Error "Duplicate usernames"
                else
                    return users
            }
