#!/usr/bin/env python3
"""Build, test and install the Luminance controller firmware.

    python build.py                           build -> firmware/
    python build.py --test                    run the tests on this computer first
    python build.py --upload                  then flash over USB (port auto-detected)
    python build.py --upload --port COM5
    python build.py --ota 192.168.1.50        then install over Wi-Fi on a controller running Luminance
    python build.py --over-wled 192.168.1.50  then install over Wi-Fi on a controller running WLED
    python build.py --monitor                 then show what the controller reports over USB

The build is reproducible because every input is pinned: PlatformIO and its Python
packages by requirements.txt, the compiler, SDK and libraries by platformio.ini.
"""
import argparse
import json
import os
import re
import secrets
import shutil
import ssl
import subprocess
import sys
import urllib.error
import urllib.request
from pathlib import Path

HERE = Path(__file__).resolve().parent
VENV = HERE / ".venv"  # private PlatformIO install, safe to delete
PYTHON = VENV / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
BUILT = HERE / ".pio" / "build" / "esp32"
VERSION_FILE = HERE.parent.parent / "version.txt"  # one version for the firmware and the app


def run(*command, **kwargs):
    print("\n>", *command, flush=True)
    subprocess.run([str(part) for part in command], check=True, **kwargs)


def add_certificates(bundle):
    """Add the root certificates this computer trusts to a list of certificates (a PEM file).

    Antivirus HTTPS scanning and corporate proxies re-sign TLS traffic with their own root
    certificate. The system trusts it, but PlatformIO and git bring their own lists and fail
    with "unable to get local issuer certificate". Certificate verification stays on.
    Returns whether there was anything to add.
    """
    known = bundle.read_text(encoding="utf-8")
    trusted = map(ssl.DER_cert_to_PEM_cert, ssl.create_default_context().get_ca_certs(binary_form=True))
    missing = [certificate for certificate in trusted if certificate.strip() not in known]
    if missing:
        bundle.write_text(known.rstrip() + "\n\n" + "\n".join(missing), encoding="utf-8")
    return bool(missing)


def certificates_of(python):
    """The list that the requests library uses in the given Python environment."""
    return Path(subprocess.check_output([str(python), "-c", "import certifi; print(certifi.where())"], text=True).strip())


def trust_system(env):
    """Let PlatformIO's downloads work behind HTTPS scanning, see add_certificates()."""
    bundle = VENV / "ca-bundle.pem"
    shutil.copy(certificates_of(PYTHON), bundle)
    add_certificates(bundle)
    for variable in ("REQUESTS_CA_BUNDLE", "SSL_CERT_FILE", "GIT_SSL_CAINFO"):
        env[variable] = str(bundle)


def trust_platform(env):
    """The same for the Python environment that the ESP32 platform creates at its first start.

    From then on the platform only uses the list in there. Returns whether it was changed.
    """
    info = subprocess.check_output([str(PYTHON), "-m", "platformio", "system", "info", "--json-output"], env=env, text=True)
    penv = Path(json.loads(info)["core_dir"]["value"]) / "penv"
    python = penv / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
    return python.exists() and add_certificates(certificates_of(python))


def platformio(*arguments, env):
    """Run PlatformIO. The very first start may fail for want of a certificate; then once more."""
    command = [PYTHON, "-m", "platformio", *arguments]
    trust_platform(env)
    try:
        run(*command, cwd=HERE, env=env)
    except subprocess.CalledProcessError:
        if not trust_platform(env):
            raise
        print("\nOnce more, now with the certificates this computer trusts.")
        run(*command, cwd=HERE, env=env)


def version():
    if not VERSION_FILE.is_file():
        sys.exit(f"{VERSION_FILE} is missing. It has to contain the version of firmware and app, like 1.2.3")
    text = VERSION_FILE.read_text(encoding="utf-8", errors="replace").strip()
    if not re.fullmatch(r"\d+\.\d+\.\d+", text):
        sys.exit(f"{VERSION_FILE}: expected a version like 1.2.3, found {text!r}")
    return text


def send_firmware(url, firmware, file_field, fields=(), headers=None):
    """Upload the firmware the way a browser form does. Returns the controller's answer."""
    boundary = "----luminance" + secrets.token_hex(16)
    body = b""
    for name, value in fields:
        body += f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode()
    body += (
        f'--{boundary}\r\nContent-Disposition: form-data; name="{file_field}"; filename="firmware.bin"\r\n'
        "Content-Type: application/octet-stream\r\n\r\n"
    ).encode()
    body += firmware.read_bytes() + f"\r\n--{boundary}--\r\n".encode()
    request = urllib.request.Request(url, data=body, method="POST", headers=dict(headers or {}))
    request.add_header("Content-Type", f"multipart/form-data; boundary={boundary}")
    print(f"Sending {firmware.name} ({firmware.stat().st_size:,} bytes) to {url} ...", flush=True)
    try:
        with urllib.request.urlopen(request, timeout=180) as reply:
            return reply.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        answer = re.sub(r"<[^>]+>", " ", error.read().decode("utf-8", "replace"))
        sys.exit(f"\nThe controller refused ({error.code}): {' '.join(answer.split())[:300]}")
    except OSError as error:
        sys.exit(f"\nNo connection to {url}: {error}")


def read_json(url, attempts=3):
    """A busy controller sometimes misses one request, so ask up to three times."""
    for attempt in range(attempts):
        try:
            with urllib.request.urlopen(url, timeout=10) as reply:
                return json.load(reply)
        except (OSError, ValueError) as error:
            if attempt == attempts - 1:
                sys.exit(f"\nNo usable answer from {url}: {error}")
            print(f"No answer from {url} yet ({error}), asking again...", flush=True)


def install_over_wifi(host, firmware):
    status = read_json(f"http://{host}/api/status")
    if "version" not in status or "layoutId" not in status:
        sys.exit(f"\nThe device at {host} does not look like a Luminance controller.")
    print(f"\nThe controller at {host} runs Luminance {status['version']}.")
    headers = {"X-Requested-With": "luminance"}
    send_firmware(f"http://{host}/update", firmware, "firmware", headers=headers)
    print("Installed. The controller restarts with the new firmware.")


def install_over_wled(host, firmware):
    info = read_json(f"http://{host}/json/info")
    if info.get("brand") != "WLED":
        sys.exit(f"\nThe device at {host} does not look like a WLED controller.")
    print(f"\nThe controller at {host} runs WLED {info.get('ver', '?')}.")
    # WLED only accepts its own builds unless told to skip that check, like the
    # "Ignore firmware validation" box on its update page. The field must come first.
    send_firmware(f"http://{host}/update", firmware, "update", fields=[("skipValidation", "1")])
    print(
        "Installed. The controller restarts as Luminance and opens a Wi-Fi network whose name\n"
        'begins with "Luminance-": join it with a phone to enter your Wi-Fi details (README.md).'
    )


def main():
    parser = argparse.ArgumentParser(description="Build, test and install the Luminance firmware.")
    parser.add_argument("--test", action="store_true", help="run the tests on this computer before building")
    parser.add_argument("--upload", action="store_true", help="flash the ESP32 over USB after building")
    parser.add_argument("--port", help="serial port, e.g. COM5 (default: auto-detect)")
    parser.add_argument("--ota", metavar="ADDRESS", help="install over Wi-Fi on a controller running Luminance")
    parser.add_argument("--over-wled", metavar="ADDRESS", help="install over Wi-Fi on a controller running WLED")
    parser.add_argument("--monitor", action="store_true",
                        help="show what the controller reports over USB (Ctrl+C ends it)")
    args = parser.parse_args()

    # Before anything is built, so that a wrong version.txt is reported at once.
    name = f"Luminance_{version()}"

    env = os.environ.copy()
    env.update(PYTHONIOENCODING="utf-8", PYTHONUTF8="1")  # PlatformIO prints characters a Windows console may lack
    if not PYTHON.exists():
        run(sys.executable, "-m", "venv", VENV)
    run(PYTHON, "-m", "pip", "install", "--quiet", "--disable-pip-version-check",
        "-r", HERE / "requirements.txt", env=env)
    trust_system(env)

    if args.test:
        platformio("test", "--environment", "native", env=env)
    platformio("run", "--environment", "esp32", env=env)

    firmware = HERE / "firmware" / f"{name}.bin"
    full = firmware.with_name(f"{name}_full.bin")
    firmware.parent.mkdir(exist_ok=True)
    shutil.copy(BUILT / "firmware.bin", firmware)
    shutil.copy(BUILT / "firmware.factory.bin", full)
    print(f"\nFirmware: {firmware} ({firmware.stat().st_size:,} bytes)")
    print(f"For a first install over USB, at address 0: {full} ({full.stat().st_size:,} bytes)")

    if args.upload:
        port = ["--upload-port", args.port] if args.port else []
        platformio("run", "--environment", "esp32", "--target", "upload", *port, env=env)
    if args.ota:
        install_over_wifi(args.ota, firmware)
    if args.over_wled:
        install_over_wled(args.over_wled, firmware)
    if args.monitor:
        port = ["--port", args.port] if args.port else []
        platformio("device", "monitor", "--environment", "esp32", *port, env=env)


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        sys.exit(f"\nFailed (exit code {error.returncode}): {error.cmd[0]}")
    except KeyboardInterrupt:
        pass  # Ctrl+C is how the monitor is ended
