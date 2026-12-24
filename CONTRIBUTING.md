# Contributing

Thank you for helping! Issues and pull requests are welcome in English or German.

> [!CAUTION]
> Never attach a backup or a program list. They can contain login names, stream keys and other private data. The inspection report contains folder and file names; please read it before you post it.

## Test a program

Hardware the maintainer does not own (everything except Simucube) depends on you.

1. Make a separate copy of the program's settings folder.
2. Create a backup with iRbackup.
3. Change a setting in the program and close it.
4. Restore the backup, start the program and check that the old setting is back.
5. Open a **Test result** issue. After a successful test, ⬜ becomes ✅ in the README.

## Report a storage location

Click **Create report …** at the bottom of the window. The report compares the known folders with those on your PC. Your user and computer names are replaced. Attach the relevant section to a **Program or storage location** issue.

## Change the code

- Build and test with `build.ps1`. It needs only Windows 11. The EXE is created only if all tests pass.
- The included compiler supports **C# 5**: no `$"…"`, `?.`, `nameof` or expression bodies. Warnings count as errors.
- All storage locations are in `src/Catalog.cs`:
  - Never change or delete an existing ID, or old backups can no longer be restored. A new folder gets a new ID.
  - Every title and hint needs a German and an English text.
  - Set `Verified = true` only after a check on a real installation, and name the source in a comment.
  - Update `Date`, and add new programs to the table in the README.
- Tests use invented data in temporary folders. Never add real IDs, names or files.
- Code comments are in German, but English is fine too.

By contributing you agree that your work is published under the GPL-3.0.
