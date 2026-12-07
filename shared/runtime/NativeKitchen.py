import ast
import hashlib
import importlib
import json
import os
import sys
import threading
import time
import zipfile
import subprocess
from pathlib import Path

APP_ROOT = Path(__file__).resolve().parent.parent
ROOT = APP_ROOT / "data" / "ttyd"
USER_ROOT = Path(
    os.environ.get(
        "TTYD_USER_DATA",
        str(Path(os.environ.get("APPDATA", Path.home())) / "ArchipelagoTrackerSuite" / "ttyd"),
    )
)


def apworld_path():
    detected = os.environ.get("TTYD_APWORLD", "")
    if detected and Path(detected).is_file():
        return Path(detected)
    settings_path = USER_ROOT / "runtime-settings.json"
    settings = (
        json.loads(settings_path.read_text(encoding="utf-8-sig")) if settings_path.exists() else {}
    )
    configured = settings.get("apworld_path", "")
    if configured:
        path = Path(configured)
        path = path if path.is_absolute() else APP_ROOT / path
        if path.is_file():
            return path
    bundled = APP_ROOT / "ttyd.apworld"
    if bundled.is_file():
        return bundled
    result = subprocess.run(
        [
            "powershell.exe",
            "-NoProfile",
            "-NonInteractive",
            "-ExecutionPolicy",
            "Bypass",
            "-File",
            str(APP_ROOT / "runtime" / "Resolve-Dependency.ps1"),
            "-Kind",
            "ttyd",
            "-AppRoot",
            str(APP_ROOT),
        ],
        capture_output=True,
        text=True,
        check=True,
        timeout=20,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    detected = result.stdout.strip()
    if detected and Path(detected).is_file():
        return Path(detected)
    raise FileNotFoundError("Select the installed TTYD APWorld in the cooking tracker.")


KEY = bytes(
    [0xA5, 0x1C, 0x7E, 0x33, 0xC9, 0x58, 0xE2, 0x0F, 0x96, 0x41, 0xDB, 0x6A, 0x24, 0xB7, 0x5D, 0xF0]
)


class Reader:
    def __init__(self):
        self.module = None
        self.error = ""
        self.lock = threading.Lock()
        self.last_retry = 0
        self.flags = json.loads((ROOT / "bridge-data.json").read_text())["ingredients"]

    def load(self):

        apworld = apworld_path()
        digest = hashlib.sha256(apworld.read_bytes()).hexdigest()[:16]
        cache = USER_ROOT / ".runtime" / digest
        with zipfile.ZipFile(apworld) as z:
            data = ast.parse(z.read("ttyd/Data.py").decode())
            flags = next(
                ast.literal_eval(n.value)
                for n in data.body
                if isinstance(n, ast.Assign)
                and any(
                    isinstance(t, ast.Name) and t.id == "INGREDIENT_UNLOCK_FLAGS" for t in n.targets
                )
            )
            items = json.loads(z.read("ttyd/json/items.json"))
            names = {x["rom_id"]: x["item_name"] for x in items}
            actual = {names[r]: f for r, f in flags.items()}
            if actual != self.flags:
                raise RuntimeError(
                    "Installed TTYD ingredient layout changed; update this tracker before using Dolphin sync."
                )
            prefix = "ttyd/lib/dolphin_memory_engine_ttyd/"
            for n in z.namelist():
                if not n.startswith(prefix) or n.endswith("/"):
                    continue
                relative = n[len("ttyd/lib/") :]
                target = (cache / relative).resolve()
                if not target.is_relative_to(cache.resolve()):
                    raise RuntimeError("Invalid package path")
                is_notice = target.name.upper() in {
                    "LICENSE",
                    "LICENSE.TXT",
                    "NOTICE",
                    "NOTICE.TXT",
                }
                if target.suffix not in {".py", ".pyd", ".dll"} and not is_notice:
                    continue
                if not target.exists():
                    target.parent.mkdir(parents=True, exist_ok=True)
                    target.write_bytes(z.read(n))
        sys.path.insert(0, str(cache))
        if hasattr(os, "add_dll_directory"):
            self.dll_dir = os.add_dll_directory(str(cache / "dolphin_memory_engine_ttyd"))
        self.module = importlib.import_module("dolphin_memory_engine_ttyd")

    def flag(self, n):
        address = 0x803DAC18 + 0x178 + (n >> 5) * 4 + 3 - ((n & 31) >> 3)
        return bool(self.module.read_byte(address) & (1 << (n & 7)))

    def read(self):
        with self.lock:
            try:
                if self.module is None:
                    if time.time() - self.last_retry < 10:
                        return {"ok": False, "message": self.error or "Starting Dolphin reader"}
                    self.last_retry = time.time()
                    self.load()
                d = self.module
                if not d.is_hooked():
                    d.hook()
                if not d.is_hooked():
                    return {"ok": False, "message": "Waiting for Dolphin"}
                if d.read_bytes(0x80000000, 6) != b"G8ME01":
                    return {"ok": False, "message": "Waiting for the GameCube US TTYD game"}
                protocol = d.read_word(0x800031F8)
                if protocol < 1 or protocol > 3:
                    return {
                        "ok": False,
                        "message": "Unsupported TTYD mod protocol; using AP item history only",
                    }
                if d.read_byte(0x80003228) != 1:
                    return {"ok": False, "message": "Load your TTYD save to sync the kitchen"}
                raw = d.read_bytes(0x80003210, 16)
                if protocol >= 2:
                    raw = bytes(b ^ k for b, k in zip(raw, KEY))
                seed = raw.rstrip(b"\0").decode("utf-8", errors="replace")
                slot = d.read_bytes(0x80003200, 16).rstrip(b"\0").decode("utf-8", errors="replace")
                return {
                    "ok": True,
                    "seed": seed,
                    "slot": slot,
                    "unlocked": [n for n, f in self.flags.items() if self.flag(f)],
                    "cookbook": self.flag(5392),
                    "kitchen": self.flag(1188),
                    "updated": time.time(),
                }
            except Exception as e:
                self.error = "Dolphin sync unavailable: " + str(e)
                if self.module:
                    try:
                        self.module.un_hook()
                    except Exception:
                        pass
                return {"ok": False, "message": self.error}


if __name__ == "__main__":
    reader = Reader()
    while True:
        data = dict(reader.read(), observed=time.time())
        print(json.dumps(data), flush=True)
        time.sleep(2)
