# tmxcli setup

Building needs the .NET 10 SDK.

```powershell
dotnet test tests
```

The tests edit copies of the maps and tilesets in `tests/Content` in a temp folder, never the originals. Those files differ in line endings, indentation and attributes on purpose, because the tests check that edits keep them. Change them with `tmxcli` or Tiled, not a text editor that reformats.

To make `tmxcli.exe`, one file that runs without .NET installed (Native AOT):

```powershell
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none -o publish
```

This needs Visual Studio's "Desktop development with C++" workload. The first line is there because the build runs `vswhere.exe` from the PATH and fails without it.

## Releasing

Run the **Release** workflow on GitHub. `test` makes a draft, and `release` publishes. Projects that use tmxcli download the newest release from `https://github.com/vchelaru/tmxcli/releases/latest/download/tmxcli-win-x64.zip`.
