# tmxcli setup

`tmxcli.exe` is committed, so using it needs no setup. Building needs the .NET 10 SDK. In `tools\tmxcli`:

```powershell
dotnet test tests
```

The tests edit copies of the game's maps and tilesets in a temp folder, never the originals.

To make `tmxcli.exe`, one file that runs without .NET installed (Native AOT):

```powershell
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
dotnet publish src -c Release -r win-x64 -p:PublishAot=true -p:DebugType=none -o publish
Move-Item -Force publish\tmxcli.exe .
```

This needs Visual Studio's "Desktop development with C++" workload. The first line is there because the build runs `vswhere.exe` from the PATH and fails without it. Commit the new `tmxcli.exe` with the source change; everyone gets it on their next pull.
