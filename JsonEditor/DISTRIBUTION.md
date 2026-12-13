# Windows build and distribution

## Requirements

Build on Windows with the .NET 10 SDK or a newer SDK that can target .NET 10, plus access to NuGet for the desktop runtime packs and project dependencies. A supported Windows desktop environment is required to run the WPF app; see Microsoft's [Windows support matrix](https://learn.microsoft.com/en-us/dotnet/core/install/windows) for current .NET 10 operating-system support. Use `win-x64` for 64-bit x86 Windows or `win-arm64` for Windows on ARM.

The published executables are self-contained: the target computer does **not** need the .NET SDK or a separately installed .NET Desktop Runtime. Each architecture needs its own build. The release includes the runtime, so rebuild and redistribute it to pick up runtime security updates.

## Build, test and publish

From the solution directory in PowerShell:

```powershell
dotnet restore JsonEditor.sln
dotnet build JsonEditor.sln -c Release
dotnet test JsonEditor.sln -c Release --no-build

dotnet publish JsonEditor.Desktop/JsonEditor.Desktop.csproj `
  -p:PublishProfile=WindowsX64 -o artifacts/publish/win-x64
```

The x64 output is `artifacts/publish/win-x64/JsonEditor.exe`. To build the optional ARM64 output:

```powershell
dotnet publish JsonEditor.Desktop/JsonEditor.Desktop.csproj `
  -p:PublishProfile=WindowsArm64 -o artifacts/publish/win-arm64
```

The ARM64 output is `artifacts/publish/win-arm64/JsonEditor.exe`. Each profile uses Release, self-contained single-file publishing and disables trimming; WPF and its dependencies are not assumed to be trim-safe. Native runtime libraries are bundled for extraction. As described in Microsoft's [single-file deployment documentation](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview), extraction occurs under `%TEMP%/.net` by default, so the user needs a writable temporary directory and enough disk space. First launch may take longer.

For a clean output directory, publish to a new empty directory. Publishing into an existing directory can leave files from an earlier build. Verify the output and optionally calculate a checksum:

```powershell
Get-ChildItem artifacts/publish/win-x64
Get-FileHash artifacts/publish/win-x64/JsonEditor.exe -Algorithm SHA256
```

The assembly and executable carry the JsonEditor product name, version `1.0.0`, and application icon. The project does not configure code signing or an installer. Sign and package the executable according to your distribution process if required.

## Install and run

Copy the executable for the target architecture to a folder the user can run from, then double-click it. No installer is required. Preferences are stored separately in `%LocalAppData%/JsonEditor/settings.json`; the program does not store document contents there.

To open one file at startup, pass its path as one argument. Quote paths containing spaces:

```powershell
& 'C:\Apps\JsonEditor\JsonEditor.exe' 'C:\Documents\example file.json'
```

If the file cannot be opened, the app reports the error and remains open. Multiple file arguments are not supported.

## Optional JSON file association

JsonEditor does not register itself or change the default `.json` application. To opt in, right-click a `.json` file in File Explorer, choose **Open with > Choose another app**, browse to the installed `JsonEditor.exe` if needed, and select **Always** rather than **Just once**. Windows wording varies by version. The default can be changed later in **Settings > Apps > Default apps**; see [Microsoft's default-app instructions](https://support.microsoft.com/en-gb/windows/apps/change-default-apps-in-windows). Keep the executable at the selected path or update the association after moving it.

## Verification

The x64 package was launched on the development Windows machine with runtime lookup pointed at a nonexistent directory, both without arguments and with a JSON filename containing spaces. It stayed running and its window title showed the expected title in each case. The development machine also has SDKs and runtimes installed, so this is **not** a clean-machine test. The ARM64 package was published and its executable architecture checked, but was not run on ARM64 hardware.

Before distribution, test on a fresh supported Windows machine or VM without the SDK or .NET Desktop Runtime: copy the matching executable, launch it, open a disposable JSON file by command line and through the UI, edit and save a copy, and verify unsaved-change protection. Run the [manual acceptance checklist](acceptance/MANUAL_ACCEPTANCE.md), including scaling and accessibility checks, on the target architecture. Record the Windows version, architecture, and results.
