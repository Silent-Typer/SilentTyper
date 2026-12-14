"""Writes the real SilentTyper app icon (chosen design: option 8, "glass keys").

Run:  python packaging/make_icon.py
Writes src/Shared-UI/Assets/SilentTyper.png (1024px; window, tray, and the Mac icon)
   and src/Shared-UI/Assets/SilentTyper.ico (Windows exe, 16-256px).

To switch to another design, change CHOSEN to a different function from
icon_options.py (o1 ... o20).
"""
from pathlib import Path
import icon_options

CHOSEN = icon_options.o8
ASSETS = Path(__file__).resolve().parent.parent / "src" / "Shared-UI" / "Assets"


def main():
    icon_options.N = 4096
    icon_options.RENDER_SIZE = 1024
    art = CHOSEN()
    art.save(ASSETS / "SilentTyper.png")
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    art.save(ASSETS / "SilentTyper.ico", sizes=[(s, s) for s in sizes])
    print("Wrote", ASSETS / "SilentTyper.png", "and", ASSETS / "SilentTyper.ico")


if __name__ == "__main__":
    main()
