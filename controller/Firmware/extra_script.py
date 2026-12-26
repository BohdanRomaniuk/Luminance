"""PlatformIO extra script for the ESP32 build (see platformio.ini).

The version comes from version.txt in the root folder of the repository, the one place where it
is written for the firmware and the app. It reaches the code as LUMINANCE_VERSION.
"""
import re
from pathlib import Path

Import("env")  # noqa: F821 - provided by PlatformIO

VERSION_FILE = Path(env.subst("$PROJECT_DIR")).parent.parent / "version.txt"  # noqa: F821
if not VERSION_FILE.is_file():
    raise SystemExit(f"{VERSION_FILE} is missing. It has to contain the version of firmware and app, like 1.2.3")
version = VERSION_FILE.read_text(encoding="utf-8", errors="replace").strip()
if not re.fullmatch(r"\d+\.\d+\.\d+", version):
    raise SystemExit(f"{VERSION_FILE}: expected a version like 1.2.3, found {version!r}")
env.Append(CPPDEFINES=[("LUMINANCE_VERSION", env.StringifyMacro(version))])  # noqa: F821

# This file writes the time of the build into the log. Without this line it would be the time at
# which the file itself was changed last.
env.AlwaysBuild("$BUILD_DIR/src/main.cpp.o")  # noqa: F821
