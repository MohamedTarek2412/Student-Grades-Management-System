namespace StudentGrades.Core

open System
open System.Globalization
open System.Text

/// Input validation. Each function returns the cleaned (trimmed) value or an AppError.
///
/// Text fields (IDs, names, courses, usernames) must not be blank, must not exceed their length
/// limit and must not contain hidden characters. Hidden characters are checked on the RAW input, so
/// a trailing line break is rejected rather than silently trimmed:
///   * control characters (line breaks, tabs, NUL ...) and line/paragraph separators;
///   * invisible Unicode "format" characters: zero-width space, word joiner, byte-order mark,
///     soft hyphen, left-to-right / right-to-left / Arabic letter marks, bidi embeddings and overrides.
/// One careful exception keeps genuine Arabic-script text working: in NAMES and COURSES a
/// zero-width non-joiner or joiner (U+200C / U+200D) is allowed when it sits directly between two
/// Arabic-script letters (for example Persian "می\u200Cخواهم"), where it changes how the word is drawn.
/// Everywhere else it is rejected. Ordinary Arabic letters, diacritics, tatweel and Arabic-Indic
/// digits are never affected.
module Validation =

    let private inArabicBlocks (v: int) =
        (v >= 0x0600 && v <= 0x06FF)
        || (v >= 0x0750 && v <= 0x077F)
        || (v >= 0x08A0 && v <= 0x08FF)
        || (v >= 0xFB50 && v <= 0xFDFF)
        || (v >= 0xFE70 && v <= 0xFEFE)

    /// An Arabic-script letter, tatweel or diacritic - what a joiner may sit between.
    let private isArabicWordChar (r: Rune) =
        inArabicBlocks r.Value
        && (match Rune.GetUnicodeCategory r with
            | UnicodeCategory.OtherLetter
            | UnicodeCategory.ModifierLetter
            | UnicodeCategory.NonSpacingMark -> true
            | _ -> false)

    let private hasHiddenCharacters (allowJoiners: bool) (text: string) : bool =
        let runes = [| for r in text.EnumerateRunes() -> r |]
        runes
        |> Array.mapi (fun i r -> i, r)
        |> Array.exists (fun (i, r) ->
            match Rune.GetUnicodeCategory r with
            | UnicodeCategory.Control
            | UnicodeCategory.LineSeparator
            | UnicodeCategory.ParagraphSeparator -> true
            | UnicodeCategory.Format ->
                let isJoiner = r.Value = 0x200C || r.Value = 0x200D
                let allowed =
                    allowJoiners
                    && isJoiner
                    && i > 0
                    && i < runes.Length - 1
                    && isArabicWordChar runes.[i - 1]
                    && isArabicWordChar runes.[i + 1]
                not allowed
            | _ -> false)

    let private checkText
        (field: string)
        (maxLength: int)
        (allowJoiners: bool)
        (blank: AppError)
        (raw: string)
        : Result<string, AppError> =
        if String.IsNullOrWhiteSpace raw then Error blank
        elif hasHiddenCharacters allowJoiners raw then Error(InvalidCharacters field)
        else
            let trimmed = raw.Trim()
            if trimmed.Length > maxLength then Error(FieldTooLong(field, maxLength)) else Ok trimmed

    let validateId (id: string) : Result<string, AppError> =
        checkText "Student ID" Constants.MaxIdLength false InvalidId id

    let validateName (name: string) : Result<string, AppError> =
        checkText "Student name" Constants.MaxNameLength true InvalidName name

    let validateCourse (course: string) : Result<string, AppError> =
        checkText "Course name" Constants.MaxCourseLength true InvalidCourse course

    let validateUsername (username: string) : Result<string, AppError> =
        checkText "Username" Constants.MaxUsernameLength false InvalidUsername username

    /// Range check. Negative zero is normalised to 0 so it can never be stored or shown as "-0".
    let validateScore (score: float) : Result<float, AppError> =
        if Double.IsNaN score || score < Constants.MinScore || score > Constants.MaxScore then
            Error(InvalidScore score)
        else
            Ok(if score = 0.0 then 0.0 else score)

    // Direction marks that Windows and word processors can add around pasted numbers.
    let private directionMarks =
        [| '\u200E'; '\u200F'; '\u061C'; '\u202A'; '\u202B'; '\u202C'; '\u202D'; '\u202E'
           '\u2066'; '\u2067'; '\u2068'; '\u2069' |]

    /// Reads a score typed by a person, independent of the Windows regional settings.
    /// Accepts "87.5" and "87,5" (also the Arabic decimal separator and Arabic-Indic digits) and
    /// ignores direction marks at the very start or end. Text that mixes separators ("1,234.5"),
    /// has exponents ("1e2"), words ("NaN") or hidden characters in the middle is rejected.
    /// This only reads the number; the 0-100 range is checked by validateScore.
    let parseScore (text: string) : Result<float, AppError> =
        let raw = (match text with null -> "" | t -> t).Trim().Trim(directionMarks).Trim()
        let normalised =
            raw
            |> String.map (fun c ->
                if c = ',' || c = '٫' then '.'
                elif Char.IsDigit c then char (int '0' + int (Char.GetNumericValue c))
                else c)
        let styles = NumberStyles.AllowLeadingSign ||| NumberStyles.AllowDecimalPoint
        match Double.TryParse(normalised, styles, CultureInfo.InvariantCulture) with
        | true, v when Double.IsFinite v -> Ok(if v = 0.0 then 0.0 else v)
        | _ -> Error(InvalidNumber raw)
