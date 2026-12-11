module AuthorizationTests

open Xunit
open StudentGrades.Core

[<Theory>]
[<InlineData(0)>]
[<InlineData(1)>]
[<InlineData(2)>]
[<InlineData(3)>]
let ``admin has every permission`` (i: int) =
    let p = [ ViewStudents; ViewReports; ManageStudents; ManageGrades ].[i]
    Assert.True(Authorization.can Admin p)

[<Fact>]
let ``viewer can only read`` () =
    Assert.True(Authorization.can Viewer ViewStudents)
    Assert.True(Authorization.can Viewer ViewReports)
    Assert.False(Authorization.can Viewer ManageStudents)
    Assert.False(Authorization.can Viewer ManageGrades)

[<Fact>]
let ``require returns Unauthorized for viewer writes`` () =
    Assert.Equal(Error Unauthorized, Authorization.require Viewer ManageStudents)
    Assert.Equal(Ok(), Authorization.require Admin ManageStudents)
