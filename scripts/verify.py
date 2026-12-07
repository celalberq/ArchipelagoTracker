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
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    for key, name in [
        ("spicy", "Spicy64Tracker"),
        ("ttyd", "TTYDCooking"),
        ("archipelago", "ArchipelagoTracker"),
    ]:
        archive = ROOT / "dist" / f"{name}-{VERSION}-windows-x64.zip"
        if not archive.exists():
            continue
        with zipfile.ZipFile(archive) as z:
            z.extractall(test_root)
        app = test_root / name
        original = {
            p: hashlib.sha256(p.read_bytes()).hexdigest() for p in app.rglob("*") if p.is_file()
        }
        if key == "spicy":
            (app / "tests").mkdir()
            args = [
                compiler,
                "/nologo",
                "/target:winexe",
                "/platform:x64",
                "/main:NativeSmoke",
                f'/out:{app / "NativeSmoke.exe"}',
            ]
            args += [
                "/reference:" + n + ".dll"
                for n in [
                    "System.Windows.Forms",
                    "System.Drawing",
                    "System.Web.Extensions",
                    "System.Core",
                    "System.Net.Http",
                ]
            ]
            args += [
                ROOT / "apps/spicy/src/Spicy64Native.cs",
                *sorted((ROOT / "shared/native").glob("*.cs")),
                ROOT / "tests/NativeSmoke.cs",
            ]
            run(args)
            run([app / "NativeSmoke.exe"], env=env, cwd=os.environ["TEMP"])
            print((app / "tests/native-smoke-result.txt").read_text())
        elif key == "ttyd":
            run([app / "TTYDCooking.exe", "--self-test"], env=env, cwd=os.environ["TEMP"])
            print((test_root / "profiles/ttyd/test-result.txt").read_text())
        else:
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
