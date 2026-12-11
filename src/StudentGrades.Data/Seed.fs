namespace StudentGrades.Data

open StudentGrades.Core

/// Initial demo data, written only when the data files do not exist yet.
/// Demo credentials are documented in the README; passwords are stored hashed.
module Seed =

    [<Literal>]
    let AdminUsername = "admin"
    [<Literal>]
    let AdminPassword = "admin123"
    [<Literal>]
    let ViewerUsername = "viewer"
    [<Literal>]
    let ViewerPassword = "viewer123"

    let defaultUsers () : User list =
        [ Auth.createUser AdminUsername AdminPassword Admin
          Auth.createUser ViewerUsername ViewerPassword Viewer ]

    let private s id name (grades: (string * float) list) : Student =
        { Id = id
          Name = name
          Grades = grades |> List.map (fun (c, sc) -> { Course = c; Score = sc }) }

    /// A mix of strong, average, failing and not-yet-graded students.
    let sampleStudents () : Student list =
        [ s "S1001" "Amina Khalil" [ "Mathematics", 92.0; "Physics", 88.5; "Programming", 95.0 ]
          s "S1002" "Omar Haddad" [ "Mathematics", 67.0; "Physics", 58.0; "Programming", 74.5 ]
          s "S1003" "Lina Farouk" [ "Mathematics", 45.0; "Physics", 38.0; "Programming", 52.0 ]
          s "S1004" "Youssef Nasser" [ "Mathematics", 78.0; "Physics", 81.0; "Programming", 69.0 ]
          s "S1005" "Sara Mansour" [ "Mathematics", 55.0; "Physics", 49.5; "Programming", 61.0 ]
          s "S1006" "Karim Saleh" [ "Mathematics", 30.0; "Physics", 42.0; "Programming", 35.5 ]
          s "S1007" "Nour Ibrahim" [ "Mathematics", 99.0; "Physics", 97.0; "Programming", 100.0 ]
          s "S1008" "Hassan Taha" [] ]
