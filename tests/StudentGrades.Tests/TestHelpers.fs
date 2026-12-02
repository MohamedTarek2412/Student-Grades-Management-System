module TestHelpers

open StudentGrades.Core

let student id name (grades: (string * float) list) : Student =
    { Id = id
      Name = name
      Grades = grades |> List.map (fun (c, s) -> { Course = c; Score = s }) }

let ok r =
    match r with
    | Ok v -> v
    | Error e -> failwithf "Expected Ok but got Error %A" e

let err r =
    match r with
    | Error e -> e
    | Ok v -> failwithf "Expected Error but got Ok %A" v
