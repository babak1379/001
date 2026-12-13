# Network Monitor (Windows)

A compact, transparent, always-on-top desktop widget for live network download/upload speed and total traffic.

## Requirements

- Windows 10 or newer
- Python 3.10+
- psutil (installed from requirements.txt)

## Install and run

Open Command Prompt in this folder and run:

    py -m pip install -r requirements.txt
    py network_monitor.py

## Controls

- Left-click and drag: move the widget.
- Right-click: open the context menu.
- Change all colors: apply one color to all labels, values, and table lines.
- Reset position: move the widget back to the lower-right area of the screen.
- Exit: close the widget.

## Measurements

- Speed is displayed in decimal MB/s (bytes divided by 1,000,000).
- Usage is displayed in decimal MB accumulated since the current Windows boot session; it resets after restart.
- Network counters are sampled every 500 milliseconds.
- Totals use the combined network-interface counters reported by psutil.

## Optional standalone EXE

To build an EXE locally:

    py -m pip install pyinstaller
    py -m PyInstaller --onefile --noconsole --name NetworkMonitor network_monitor.py

The executable will be created in the dist folder.
