# Network Monitor (Windows)

A compact transparent desktop widget for live download/upload speed and total network traffic.

## Windows EXE (recommended)

The repository builds a standalone Windows executable automatically with GitHub Actions whenever files in this folder change.

1. Open the repository's **Actions** tab.
2. Select **Build Network Monitor for Windows**.
3. Open the latest successful run.
4. Download the `NetworkMonitor-Windows` artifact.

Extract the ZIP and run `NetworkMonitor.exe`. No Python installation is needed.

## Run from Python

- Windows 10 or newer
- Python 3.10+
- psutil

In Command Prompt, run:

    py -m pip install -r requirements.txt
    pyw network_monitor.py

## Controls

Right-click the widget to open its menu:

- **Change all colors**: changes every label, value, and table line together.
- **Always on top**: toggle whether the widget stays above other windows. This setting is saved.
- **Start with Windows**: toggle automatic launch when you sign in to Windows. This uses the current user's Startup registry entry and does not require administrator rights.
- **Reset position**: moves the widget to the lower-right area.
- **Exit**: closes the widget.

Left-click and drag the widget to move it.

## Measurements

- Speeds below 1 MB/s are shown in **KB/s**; speeds of 1 MB/s or more are shown in **MB/s**.
- Usage is shown in decimal MB (1 MB = 1,000,000 bytes).
- Usage totals cover the current Windows boot session and reset after restart.
- Combined network-interface counters are sampled every 500 milliseconds.

## Settings

Color and always-on-top preference are stored in:

    %APPDATA%\\NetworkMonitor\\settings.json
