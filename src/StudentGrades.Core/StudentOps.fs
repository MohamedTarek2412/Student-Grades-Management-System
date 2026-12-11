namespace StudentGrades.Core

/// Pure operations on the student list. Every mutating operation checks the caller's
/// role first, validates input, and returns a NEW list (the original is never modified).
module StudentOps =

    let tryFind (id: string) (students: Student list) : Student option =
        students |> List.tryFind (fun s -> Keys.same s.Id id)

    let private findOrError id students =
        match tryFind id students with
        | Some s -> Ok s
        | None -> Error(NotFound id)

    let private replace (updated: Student) (originalId: string) (students: Student list) =
        students |> List.map (fun s -> if Keys.same s.Id originalId then updated else s)

    // ---- students ----

    let addStudent (role: Role) (id: string) (name: string) (students: Student list) : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageStudents
            let! id = Validation.validateId id
            let! name = Validation.validateName name
            if (tryFind id students).IsSome then
                return! Error(DuplicateId id)
            else
                return students @ [ { Id = id; Name = name; Grades = [] } ]
        }

    /// Edit a student's ID and name. The ID may change as long as it stays unique.
    let editStudent
        (role: Role)
        (originalId: string)
        (newId: string)
        (newName: string)
        (students: Student list)
        : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageStudents
            let! existing = findOrError originalId students
            let! newId = Validation.validateId newId
            let! newName = Validation.validateName newName
            let clash = tryFind newId students
            match clash with
            | Some other when not (Keys.same other.Id originalId) -> return! Error(DuplicateId newId)
            | _ -> return replace { existing with Id = newId; Name = newName } originalId students
        }

    let removeStudent (role: Role) (id: string) (students: Student list) : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageStudents
            let! _ = findOrError id students
            return students |> List.filter (fun s -> not (Keys.same s.Id id))
        }

    // ---- grades ----

    let addGrade
        (role: Role)
        (studentId: string)
        (course: string)
        (score: float)
        (students: Student list)
        : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageGrades
            let! student = findOrError studentId students
            let! course = Validation.validateCourse course
            let! score = Validation.validateScore score
            if student.Grades |> List.exists (fun g -> Keys.same g.Course course) then
                return! Error(DuplicateCourse course)
            else
                let updated = { student with Grades = student.Grades @ [ { Course = course; Score = score } ] }
                return replace updated studentId students
        }

    let editGrade
        (role: Role)
        (studentId: string)
        (course: string)
        (newScore: float)
        (students: Student list)
        : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageGrades
            let! student = findOrError studentId students
            let! newScore = Validation.validateScore newScore
            if not (student.Grades |> List.exists (fun g -> Keys.same g.Course course)) then
                return! Error(NotFound course)
            else
                let grades =
                    student.Grades
                    |> List.map (fun g -> if Keys.same g.Course course then { g with Score = newScore } else g)
                return replace { student with Grades = grades } studentId students
        }

    let removeGrade
        (role: Role)
        (studentId: string)
        (course: string)
        (students: Student list)
        : Result<Student list, AppError> =
        result {
            do! Authorization.require role ManageGrades
            let! student = findOrError studentId students
            if not (student.Grades |> List.exists (fun g -> Keys.same g.Course course)) then
                return! Error(NotFound course)
            else
                let grades = student.Grades |> List.filter (fun g -> not (Keys.same g.Course course))
                return replace { student with Grades = grades } studentId students
        }

    // ---- search ----

    /// Case-insensitive match on student ID or name. A blank query returns everyone.
    let search (query: string) (students: Student list) : Student list =
        let q = (match query with null -> "" | x -> x).Trim()
        if q = "" then
            students
        else
            let has (text: string) = text.Contains(q, System.StringComparison.OrdinalIgnoreCase)
            students |> List.filter (fun s -> has s.Id || has s.Name)
