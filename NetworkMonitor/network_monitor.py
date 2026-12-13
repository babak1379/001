# Network Monitor - Windows desktop widget
# Requires: Python 3.10+ and psutil
# Run: py -m pip install psutil && pyw network_monitor.py
# Windows builds are produced automatically by .github/workflows/network-monitor-windows.yml

import ctypes
import json
import os
import sys
import time
import tkinter as tk
from tkinter import colorchooser, messagebox
import tkinter.font as tkfont

try:
    import psutil
except ImportError:
    root = tk.Tk()
    root.withdraw()
    messagebox.showerror(
        "Network Monitor",
        "کتابخانه psutil نصب نیست.\nدر Command Prompt اجرا کنید:\npy -m pip install psutil"
    )
    raise

if os.name == "nt":
    import winreg

APP_TITLE = "Network Monitor"
TRANSPARENT_KEY = "#010203"
FONT = "Segoe UI"
SETTINGS_DIR = os.path.join(os.environ.get("APPDATA", os.path.expanduser("~")), "NetworkMonitor")
SETTINGS_FILE = os.path.join(SETTINGS_DIR, "settings.json")
RUN_KEY = r"Software\Microsoft\Windows\CurrentVersion\Run"
RUN_VALUE = "NetworkMonitor"


class NetworkMonitor:
    def __init__(self):
        # Avoid duplicate launches when both a Startup-folder shortcut and the
        # registry Run entry are present.
        self._mutex = ctypes.windll.kernel32.CreateMutexW(
            None, True, "NetworkMonitor_SingleInstance_Abbas"
        )
        if ctypes.windll.kernel32.GetLastError() == 183:
            raise SystemExit(0)

        self.settings = self.load_settings()
        self.accent = self.settings.get("color", "#D9E7F2")
        self.root = tk.Tk()
        # Keep the window hidden until its final startup coordinates are set.
        self.root.withdraw()
        self.root.title(APP_TITLE)
        self.root.overrideredirect(True)
        self.root.configure(bg=TRANSPARENT_KEY)
        self.topmost_var = tk.BooleanVar(value=bool(self.settings.get("always_on_top", False)))
        self.startup_var = tk.BooleanVar(value=self.is_startup_enabled())
        self.root.attributes("-topmost", self.topmost_var.get())

        try:
            self.root.wm_attributes("-transparentcolor", TRANSPARENT_KEY)
        except tk.TclError:
            pass

        self.font_size = 10
        self.row_h = 23
        self.title_h = 25
        self.header_h = 21

        self.last = psutil.net_io_counters()
        self.last_time = time.monotonic()
        self.canvas = tk.Canvas(self.root, bg=TRANSPARENT_KEY, highlightthickness=0, bd=0)
        self.canvas.pack()
        self._drag_x = self._drag_y = 0

        for widget in (self.root, self.canvas):
            widget.bind("<ButtonPress-1>", self.start_drag)
            widget.bind("<B1-Motion>", self.drag)
            widget.bind("<ButtonRelease-1>", self.finish_drag)
            widget.bind("<Button-3>", self.show_menu)
            widget.bind("<Button-2>", self.show_menu)

        self.menu = tk.Menu(self.root, tearoff=0)
        self.menu.add_command(label="Change all colors…", command=self.choose_color)
        self.menu.add_checkbutton(label="Always on top", variable=self.topmost_var, command=self.toggle_topmost)
        self.menu.add_checkbutton(label="Start with Windows", variable=self.startup_var, command=self.toggle_startup)
        self.menu.add_command(label="Reset position", command=self.reset_position)
        self.menu.add_separator()
        self.menu.add_command(label="Exit", command=self.root.destroy)

        self.draw()
        # Apply the initial position before showing the window, avoiding the
        # visible flash at Tk's default (0, 0) location.
        self.place_initially()
        self.root.deiconify()
        self.root.after(500, self.update_stats)
        # Keep Windows startup registered even if the user previously used
        # the Startup-folder shortcut instead of the in-app switch.
        self.ensure_startup()

    def load_settings(self):
        try:
            with open(SETTINGS_FILE, "r", encoding="utf-8") as f:
                data = json.load(f)
                return data if isinstance(data, dict) else {}
        except (OSError, ValueError):
            return {}

    def save_settings(self):
        try:
            os.makedirs(SETTINGS_DIR, exist_ok=True)
            data = dict(getattr(self, "settings", {}) or {})
            data["color"] = self.accent
            data["always_on_top"] = self.topmost_var.get()
            if hasattr(self, "root") and self.root.winfo_exists():
                data["position"] = [int(self.root.winfo_x()), int(self.root.winfo_y())]
            with open(SETTINGS_FILE, "w", encoding="utf-8") as f:
                json.dump(data, f, ensure_ascii=False, indent=2)
            self.settings = data
        except OSError as exc:
            messagebox.showerror(APP_TITLE, f"Could not save settings:\n{exc}", parent=self.root)

    def default_position(self, sw, sh, w, h):
        # First launch/reset: 0.5 cm from the right edge and 4 cm above
        # the top edge of the Windows taskbar (the work area's bottom).
        dpi = self.root.winfo_fpixels("1i")
        right_gap = round(dpi * 0.5 / 2.54)
        taskbar_gap = round(dpi * 4.0 / 2.54)
        work_bottom = sh
        try:
            class RECT(ctypes.Structure):
                _fields_ = [
                    ("left", ctypes.c_long), ("top", ctypes.c_long),
                    ("right", ctypes.c_long), ("bottom", ctypes.c_long),
                ]
            work_area = RECT()
            if ctypes.windll.user32.SystemParametersInfoW(
                0x0030, 0, ctypes.byref(work_area), 0
            ):
                work_bottom = work_area.bottom
        except (AttributeError, OSError):
            pass
        return sw - w - right_gap, work_bottom - h - taskbar_gap

    def place_initially(self):
        self.root.update_idletasks()
        sw, sh = self.root.winfo_screenwidth(), self.root.winfo_screenheight()
        w, h = self.canvas.winfo_reqwidth(), self.canvas.winfo_reqheight()
        # Version the default-position layout. Existing installations already
        # have a saved position from the older build; ignore it once so this
        # corrected default is applied after upgrading, then preserve user moves.
        position_version = 2
        saved = self.settings.get("position")
        saved_version = self.settings.get("position_layout_version", 0)
        if saved_version >= position_version and isinstance(saved, (list, tuple)) and len(saved) == 2:
            try:
                x, y = int(saved[0]), int(saved[1])
            except (TypeError, ValueError):
                x, y = self.default_position(sw, sh, w, h)
        else:
            x, y = self.default_position(sw, sh, w, h)
        # Keep the whole widget visible if resolution or monitor layout changed.
        x = min(max(0, x), max(0, sw - w))
        y = min(max(0, y), max(0, sh - h))
        self.root.geometry(f"+{x}+{y}")
        self.settings["position_layout_version"] = position_version
        self.save_settings()

    def finish_drag(self, _event=None):
        self.root.update_idletasks()
        self.save_settings()

    def start_drag(self, event):
        self._drag_x = event.x_root - self.root.winfo_x()
        self._drag_y = event.y_root - self.root.winfo_y()

    def drag(self, event):
        self.root.geometry(f"+{event.x_root-self._drag_x}+{event.y_root-self._drag_y}")

    def show_menu(self, event):
        try:
            self.menu.tk_popup(event.x_root, event.y_root)
        finally:
            self.menu.grab_release()

    def choose_color(self):
        chosen = colorchooser.askcolor(color=self.accent, title="Choose widget color", parent=self.root)[1]
        if chosen:
            self.accent = chosen
            self.draw()
            self.save_settings()

    def toggle_topmost(self):
        self.root.attributes("-topmost", self.topmost_var.get())
        self.save_settings()

    def startup_command(self):
        if getattr(sys, "frozen", False):
            return f'"{sys.executable}"'
        pythonw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
        executable = pythonw if os.path.exists(pythonw) else sys.executable
        return f'"{executable}" "{os.path.abspath(__file__)}"'

    def is_startup_enabled(self):
        if os.name != "nt":
            return False
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, RUN_KEY, 0, winreg.KEY_READ) as key:
                value, _ = winreg.QueryValueEx(key, RUN_VALUE)
                return bool(value)
        except OSError:
            return False

    def set_startup(self, enabled):
        try:
            with winreg.CreateKey(winreg.HKEY_CURRENT_USER, RUN_KEY) as key:
                if enabled:
                    winreg.SetValueEx(key, RUN_VALUE, 0, winreg.REG_SZ, self.startup_command())
                else:
                    try:
                        winreg.DeleteValue(key, RUN_VALUE)
                    except FileNotFoundError:
                        pass
            return True
        except OSError:
            return False

    def ensure_startup(self):
        # Register the actual packaged EXE (or pythonw + script in source mode).
        if self.set_startup(True):
            self.startup_var.set(True)

    def toggle_startup(self):
        enabled = self.startup_var.get()
        if not self.set_startup(enabled):
            self.startup_var.set(not enabled)
            messagebox.showerror(
                APP_TITLE,
                "Could not change Windows startup setting.",
                parent=self.root
            )

    def reset_position(self):
        self.settings.pop("position", None)
        self.place_initially()

    @staticmethod
    def format_speed(mb_per_second):
        if mb_per_second < 1:
            return f"{mb_per_second * 1000:,.1f} KB/s"
        return f"{mb_per_second:,.2f} MB/s"

    def draw(self):
        c = self.canvas
        c.delete("all")
        f_title = tkfont.Font(family=FONT, size=self.font_size + 1, weight="bold")
        f_head = tkfont.Font(family=FONT, size=self.font_size, weight="bold")
        f_body = tkfont.Font(family=FONT, size=self.font_size, weight="bold")

        c.configure(width=1, height=1)
        c.update_idletasks()
        name_w = max(f_body.measure("↓ Download"), f_body.measure("↑ Upload")) + 12
        speed_w = f_body.measure("888888.88 MB/s") + 12
        usage_w = f_body.measure("888888888.88 MB") + 12
        widths = [int(name_w), int(speed_w), int(usage_w)]
        total_w = sum(widths)
        total_h = self.title_h + self.header_h + self.row_h * 2 + 2
        c.configure(width=total_w, height=total_h)

        c.create_text(5, self.title_h / 2 + 1, anchor="w", text=APP_TITLE, fill=self.accent, font=f_title)
        y_head = self.title_h + self.header_h / 2
        labels = ["Network", "Speed", "Usage"]
        x = 0
        centers = []
        for w, label in zip(widths, labels):
            centers.append(x + w / 2)
            c.create_text(x + w / 2, y_head, text=label, fill=self.accent, font=f_head)
            x += w

        y1 = self.title_h + self.header_h
        y2, y3 = y1 + self.row_h, y1 + self.row_h * 2
        for y in (self.title_h, y1, y2, y3):
            c.create_line(0, y, total_w, y, fill=self.accent, width=1)
        x = widths[0]
        c.create_line(x, self.title_h, x, y3, fill=self.accent, width=1)
        x += widths[1]
        c.create_line(x, self.title_h, x, y3, fill=self.accent, width=1)

        self.value_items = {}
        rows = [("↓ Download", "0.0 KB/s", "0.00 MB"), ("↑ Upload", "0.0 KB/s", "0.00 MB")]
        for idx, (name, speed, usage) in enumerate(rows):
            cy = y1 + self.row_h * idx + self.row_h / 2
            name_id = c.create_text(centers[0], cy, text=name, fill=self.accent, font=f_body)
            speed_id = c.create_text(centers[1], cy, text=speed, fill=self.accent, font=f_body)
            usage_id = c.create_text(centers[2], cy, text=usage, fill=self.accent, font=f_body)
            self.value_items[idx] = (name_id, speed_id, usage_id)
        self.root.update_idletasks()

    def update_stats(self):
        try:
            now = time.monotonic()
            current = psutil.net_io_counters()
            elapsed = max(now - self.last_time, 0.001)
            rx_delta = max(0, current.bytes_recv - self.last.bytes_recv)
            tx_delta = max(0, current.bytes_sent - self.last.bytes_sent)
            rx_speed = (rx_delta / 1_000_000) / elapsed
            tx_speed = (tx_delta / 1_000_000) / elapsed
            rx_total = current.bytes_recv / 1_000_000
            tx_total = current.bytes_sent / 1_000_000
            self.last, self.last_time = current, now
            for idx, (speed, usage) in enumerate(((rx_speed, rx_total), (tx_speed, tx_total))):
                _, speed_id, usage_id = self.value_items[idx]
                self.canvas.itemconfigure(speed_id, text=self.format_speed(speed))
                self.canvas.itemconfigure(usage_id, text=f"{usage:,.2f} MB")
        except Exception:
            pass
        self.root.after(500, self.update_stats)

    def run(self):
        self.root.mainloop()


if __name__ == "__main__":
    NetworkMonitor().run()
