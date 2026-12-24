"""PlatformIO extra script for the ESP32 build (see platformio.ini).

The firmware version comes from version.txt, the one place it is written. It reaches the code
as LUMINANCE_VERSION.
"""
import re
from pathlib import Path

Import("env")  # noqa: F821 - provided by PlatformIO

VERSION_FILE = Path(env.subst("$PROJECT_DIR")) / "version.txt"  # noqa: F821
version = VERSION_FILE.read_text(encoding="utf-8").strip()
if not re.fullmatch(r"\d+\.\d+\.\d+", version):
    raise SystemExit(f"{VERSION_FILE}: expected a version like 1.2.3, found {version!r}")
env.Append(CPPDEFINES=[("LUMINANCE_VERSION", env.StringifyMacro(version))])  # noqa: F821
