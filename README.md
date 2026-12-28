# Backtrack

**Every change has an undo.** Backtrack is a Windows care app built around an opt-in, reversible workflow instead of one-click "boost" claims: it shows what it found, lets you choose exactly what to change, and preserves a way back.

## Safety model

- Cleanup only scans files in the current user's temporary directory and skips directory junctions/symlinks.
- Candidates must be at least seven days old.
- Every cleanup candidate is unchecked until selected by the user.
- Cleanup moves files into a local quarantine folder; it never permanently deletes them.
- Undo restores quarantined files to their original locations.
- Machine-wide startup entries are shown but are not modified in this MVP.
- User startup entries are moved to a non-startup registry key and can be re-enabled in the app.
- Restore-point creation requires explicit confirmation and Windows administrator approval.

## Why Backtrack

Backtrack's distinguishing workflow is **review → choose → quarantine → restore**. Cleanup is never an opaque batch delete, and disabling a startup app preserves its original registry value so it can be re-enabled.

## Features

- System, storage, memory, processor, and drive overview
- Previewed temporary-file cleanup with quarantine and undo
- Current-user startup application discovery and reversible disable
- Power-plan detection and Windows power-settings shortcut
- Administrator-approved Windows restore-point creation
- Local audit log for cleanup, startup, and restore-point actions

## Build on Windows

```powershell
dotnet restore WindowsOptimizer\WindowsOptimizer.csproj
dotnet publish WindowsOptimizer\WindowsOptimizer.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=false `
  -o publish\WindowsOptimizer
```

## Installer

The repository includes `installer/Backtrack.iss` for Inno Setup 6.
After publishing to `publish\WindowsOptimizer`, open the script in Inno Setup or compile it with:

```powershell
ISCC.exe installer\Backtrack.iss
```

The generated installer is written to `dist\Backtrack-Setup.exe`.
