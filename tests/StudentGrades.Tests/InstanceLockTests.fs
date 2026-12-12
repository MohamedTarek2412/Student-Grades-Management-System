module InstanceLockTests

open System.IO
open Xunit
open StudentGrades.Data
open RepositoryTests

[<Fact>]
let ``a second instance on the same data folder is refused`` () =
    withTempDir (fun dir ->
        match InstanceLock.tryAcquire dir with
        | Ok first ->
            use _first = first
            Assert.Equal(Error AlreadyRunning, InstanceLock.tryAcquire dir |> Result.map ignore)
        | Error e -> failwithf "first instance should start: %A" e)

[<Fact>]
let ``the lock is released when the first instance exits`` () =
    withTempDir (fun dir ->
        match InstanceLock.tryAcquire dir with
        | Ok first -> first.Dispose()
        | Error e -> failwithf "%A" e
        match InstanceLock.tryAcquire dir with
        | Ok second ->
            second.Dispose()
            Assert.False(File.Exists(Path.Combine(dir, "app.lock"))) // cleaned up
        | Error e -> failwithf "second start after exit should work: %A" e)

[<Fact>]
let ``different data folders do not block each other`` () =
    withTempDir (fun dirA ->
        withTempDir (fun dirB ->
            match InstanceLock.tryAcquire dirA, InstanceLock.tryAcquire dirB with
            | Ok a, Ok b ->
                a.Dispose()
                b.Dispose()
            | a, b -> failwithf "both should start: %A %A" (Result.map ignore a) (Result.map ignore b)))

[<Fact>]
let ``an unusable data folder is reported not thrown`` () =
    withTempDir (fun dir ->
        Directory.CreateDirectory dir |> ignore
        let blocker = Path.Combine(dir, "iam-a-file")
        File.WriteAllText(blocker, "x")
        match InstanceLock.tryAcquire blocker with // a file where a folder is expected
        | Error(CannotCreate _) -> ()
        | other -> failwithf "expected CannotCreate, got %A" (Result.map ignore other))
