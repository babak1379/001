# Network Monitor - Windows desktop widget
# Requires: Python 3.10+ and psutil
# Run: py network_monitor.py

import tkinter as tk
from tkinter import colorchooser, messagebox
import tkinter.font as tkfont
import time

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

APP_TITLE = "Network Monitor"
TRANSPARENT_KEY = "#010203"
FONT = "Segoe UI"


class NetworkMonitor:
    def __init__(self):
        self.root = tk.Tk()
        self.root.title(APP_TITLE)
        self.root.overrideredirect(True)
        self.root.attributes("-topmost", True)
        self.root.configure(bg=TRANSPARENT_KEY)

        # Windows color-key transparency: only the drawn text and lines remain visible.
        try:
            self.root.wm_attributes("-transparentcolor", TRANSPARENT_KEY)
        except tk.TclError:
            pass

        # A single accent color is used for every label, value, and grid line.
        self.accent = "#D9E7F2"
        self.download_color = self.accent
        self.upload_color = self.accent
        self.header_color = self.accent
        self.line_color = self.accent
        self.font_size = 10

        self.row_h = 23
        self.title_h = 25
        self.header_h = 21

        self.last = psutil.net_io_counters()
        self.last_time = time.monotonic()
        self.rx_speed = 0.0
        self.tx_speed = 0.0
        self.rx_total = self.last.bytes_recv / 1_000_000
        self.tx_total = self.last.bytes_sent / 1_000_000

        self.canvas = tk.Canvas(
            self.root, bg=TRANSPARENT_KEY, highlightthickness=0, bd=0
        )
        self.canvas.pack()
        self._drag_x = 0
        self._drag_y = 0

        for widget in (self.root, self.canvas):
            widget.bind("<ButtonPress-1>", self.start_drag)
            widget.bind("<B1-Motion>", self.drag)
            widget.bind("<Button-3>", self.show_menu)
            widget.bind("<Button-2>", self.show_menu)

        self.menu = tk.Menu(self.root, tearoff=0)
        self.menu.add_command(label="Change all colors…", command=self.choose_color)
        self.menu.add_command(label="Reset position", command=self.reset_position)
        self.menu.add_separator()
        self.menu.add_command(label="Exit", command=self.root.destroy)

        self.draw()
        self.root.after(500, self.update_stats)
        self.root.after(100, self.place_initially)

    def place_initially(self):
        self.root.update_idletasks()
        sw = self.root.winfo_screenwidth()
        sh = self.root.winfo_screenheight()
        w = self.canvas.winfo_reqwidth()
        h = self.canvas.winfo_reqheight()
        self.root.geometry(f"+{max(10, sw-w-30)}+{max(10, sh-h-100)}")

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
        chosen = colorchooser.askcolor(
            color=self.accent, title="Choose widget color", parent=self.root
        )[1]
        if chosen:
            # One global color for every label, number, and table line.
            self.accent = chosen
            self.download_color = chosen
            self.upload_color = chosen
            self.header_color = chosen
            self.line_color = chosen
            self.draw()

    def reset_position(self):
        self.place_initially()

    def draw(self):
        c = self.canvas
        c.delete("all")

        f_title = tkfont.Font(family=FONT, size=self.font_size + 1, weight="bold")
        f_head = tkfont.Font(family=FONT, size=self.font_size, weight="bold")
        f_body = tkfont.Font(family=FONT, size=self.font_size, weight="normal")

        # Measure actual text to keep cells compact without clipping long values.
        c.configure(width=1, height=1)
        c.update_idletasks()
        name_w = max(
            f_body.measure("↓ Download"),
            f_body.measure("↑ Upload"),
        ) + 12
        speed_w = f_body.measure("888888.88 MB/s") + 12
        usage_w = f_body.measure("888888888.88 MB") + 12
        widths = [int(name_w), int(speed_w), int(usage_w)]
        total_w = sum(widths)
        total_h = self.title_h + self.header_h + self.row_h * 2 + 2

        c.configure(width=total_w, height=total_h)

        c.create_text(
            5, self.title_h / 2 + 1, anchor="w",
            text=APP_TITLE, fill=self.header_color, font=f_title
        )
        c.create_line(
            0, self.title_h, total_w, self.title_h,
            fill=self.line_color, width=1
        )

        y_head = self.title_h + self.header_h / 2
        labels = ["Network", "Speed", "Usage"]
        x = 0
        centers = []
        for w, label in zip(widths, labels):
            centers.append(x + w / 2)
            c.create_text(
                x + w / 2, y_head, text=label,
                fill=self.header_color, font=f_head
            )
            x += w

        y1 = self.title_h + self.header_h
        y2 = y1 + self.row_h
        y3 = y2 + self.row_h

        # Continuous grid: vertical rules meet every horizontal rule exactly.
        for y in (self.title_h, y1, y2, y3):
            c.create_line(0, y, total_w, y, fill=self.line_color, width=1)
        x = widths[0]
        c.create_line(x, self.title_h, x, y3, fill=self.line_color, width=1)
        x += widths[1]
        c.create_line(x, self.title_h, x, y3, fill=self.line_color, width=1)

        self.value_items = {}
        rows = [
            ("↓ Download", self.download_color, "0.00 MB/s", "0.00 MB"),
            ("↑ Upload", self.upload_color, "0.00 MB/s", "0.00 MB"),
        ]
        for idx, (name, color, speed, usage) in enumerate(rows):
            cy = y1 + self.row_h * idx + self.row_h / 2
            name_item = c.create_text(
                centers[0], cy, text=name, fill=color, font=f_body
            )
            speed_item = c.create_text(
                centers[1], cy, text=speed, fill=color, font=f_body
            )
            usage_item = c.create_text(
                centers[2], cy, text=usage, fill=self.accent, font=f_body
            )
            self.value_items[idx] = (name_item, speed_item, usage_item)

        self.root.update_idletasks()

    def update_stats(self):
        try:
            now = time.monotonic()
            current = psutil.net_io_counters()
            elapsed = max(now - self.last_time, 0.001)
            rx_delta = max(0, current.bytes_recv - self.last.bytes_recv)
            tx_delta = max(0, current.bytes_sent - self.last.bytes_sent)

            self.rx_speed = (rx_delta / 1_000_000) / elapsed
            self.tx_speed = (tx_delta / 1_000_000) / elapsed
            self.rx_total = current.bytes_recv / 1_000_000
            self.tx_total = current.bytes_sent / 1_000_000
            self.last = current
            self.last_time = now

            values = [
                (self.rx_speed, self.rx_total),
                (self.tx_speed, self.tx_total),
            ]
            for idx, (speed, usage) in enumerate(values):
                _, speed_id, usage_id = self.value_items[idx]
                self.canvas.itemconfigure(speed_id, text=f"{speed:,.2f} MB/s")
                self.canvas.itemconfigure(usage_id, text=f"{usage:,.2f} MB")
        except Exception:
            # Keep the widget alive if an adapter resets while Windows is running.
            pass

        self.root.after(500, self.update_stats)

    def run(self):
        self.root.mainloop()


if __name__ == "__main__":
    NetworkMonitor().run()
