namespace StudentGrades.Data

open System
open System.IO

type LockError =
    /// Another copy of the application already holds the lock for this data folder.
    | AlreadyRunning
    | CannotCreate of reason: string

/// Prevents two copies of the app from using the same data folder at once (their saves would
/// overwrite each other). The lock is an exclusively opened file; Windows releases it
/// automatically if the process crashes, so a stale lock cannot lock users out.
module InstanceLock =

    let private sharingViolation (e: IOException) =
        let code = e.HResult &&& 0xFFFF
        code = 32 || code = 33 // ERROR_SHARING_VIOLATION / ERROR_LOCK_VIOLATION

    /// Dispose the result to release the lock.
    let tryAcquire (directory: string) : Result<IDisposable, LockError> =
        try
            Directory.CreateDirectory directory |> ignore
            let path = Path.Combine(directory, "app.lock")
            let stream =
                new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose)
            Ok(stream :> IDisposable)
        with
        | :? IOException as e when sharingViolation e -> Error AlreadyRunning
        | :? IOException as e -> Error(CannotCreate e.Message)
        | :? UnauthorizedAccessException as e -> Error(CannotCreate e.Message)
