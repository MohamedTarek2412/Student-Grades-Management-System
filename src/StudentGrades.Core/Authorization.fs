namespace StudentGrades.Core

/// Role-based permissions. Admin may do everything; Viewer is read-only.
module Authorization =

    let can (role: Role) (permission: Permission) : bool =
        match role, permission with
        | Admin, _ -> true
        | Viewer, (ViewStudents | ViewReports) -> true
        | Viewer, (ManageStudents | ManageGrades) -> false

    let require (role: Role) (permission: Permission) : Result<unit, AppError> =
        if can role permission then Ok() else Error Unauthorized
