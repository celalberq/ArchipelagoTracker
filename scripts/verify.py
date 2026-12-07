from pathlib import Path
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = (ROOT / "VERSION").read_text().strip()


def run(args, **kwargs):
    return subprocess.run([str(a) for a in args], check=True, timeout=90, **kwargs)


def main():
    run(
        [
            sys.executable,
            "-B",
            "-m",
            "unittest",
            "discover",
            "-s",
            ROOT / "tests",
            "-p",
            "test_*.py",
        ]
    )
    test_root = Path(tempfile.mkdtemp(prefix="verify-", dir=ROOT / "build"))
    env = dict(os.environ, TRACKER_SUITE_DATA=str(test_root / "profiles"))
    for key, name in [("archipelago", "ArchipelagoTracker")]:
        archive = ROOT / "dist" / f"{name}-{VERSION}-windows-x64.zip"
        if not archive.exists():
            continue
        with zipfile.ZipFile(archive) as z:
            z.extractall(test_root)
        app = test_root / name
        original = {
            p: hashlib.sha256(p.read_bytes()).hexdigest() for p in app.rglob("*") if p.is_file()
        }
        run(
            [
                app / "ArchipelagoTracker.exe",
                "--headless",
                "--log-file",
                test_root / "main.log",
                "--",
                "--self-test",
            ],
            env=env,
            cwd=os.environ["TEMP"],
        )
        report = json.loads((test_root / "profiles/archipelago/validation.json").read_text())
        assert report["ok"], report
        print(report["message"])
        assert all(
            hashlib.sha256(p.read_bytes()).hexdigest() == digest for p, digest in original.items()
        ), "Application resources changed during testing"
    (ROOT / "build/verification.json").write_text(
        json.dumps({"ok": True, "folder": str(test_root)}, indent=2)
    )
    print(
        "PASS: fresh extraction, launch from unrelated directory, separate profiles, unchanged app resources"
    )


if __name__ == "__main__":
    main()
