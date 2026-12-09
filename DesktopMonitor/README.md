# Desktop CPU & RAM Monitor

A tiny Windows 10 desktop widget showing live CPU and RAM usage percentages.

## Features
- Two rows: CPU and RAM; each shows only a percentage.
- Transparent background, no title/header.
- Refreshes once per second.
- Intended to live on the desktop behind normal application windows.
- Drag it to any desktop position; the last position is saved.
- Registers itself to start with the current Windows user.
- Published as a self-contained, single-file Windows x64 executable.

## Download
Open the repository's **Actions** tab, select the latest **Build CPU RAM Desktop EXE** run, and download the artifact named **DesktopCpuRamMonitor-Windows10-x64**. Extract the ZIP and run `DesktopCpuRamMonitor.exe`.

The build targets Windows x64 and .NET 8 self-contained, so .NET does not need to be installed separately.
