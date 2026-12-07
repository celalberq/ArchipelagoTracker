import argparse
import json
import os
import subprocess
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
VERSION = (ROOT / "VERSION").read_text().strip()
NAMES = {"archipelago": "ArchipelagoTracker", "spicy": "Spicy64Tracker", "ttyd": "TTYDCooking"}


def wait(process, timeout):
    try:
        return process.wait(timeout=timeout)
    except subprocess.TimeoutExpired:
        subprocess.run(["taskkill", "/PID", str(process.pid), "/T", "/F"], capture_output=True)
        raise


def main():
    parser = argparse.ArgumentParser(
        description="Opt-in read-only live tests against a room explicitly supplied by the developer."
    )
    parser.add_argument("--server", required=True)
    parser.add_argument("--spicy-slot", required=True)
    parser.add_argument("--ttyd-slot", required=True)
    args = parser.parse_args()
    server = args.server if "://" in args.server else "wss://" + args.server
    stage = Path(tempfile.mkdtemp(prefix="live-verify-", dir=ROOT / "build"))
    apps = {}
    for key, name in NAMES.items():
        with zipfile.ZipFile(ROOT / "dist" / f"{name}-{VERSION}-windows-x64.zip") as z:
            z.extractall(stage)
        apps[key] = stage / name
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    profiles = stage / "profiles"
    processes = []
    for app, slot in [("spicy", args.spicy_slot), ("ttyd", args.ttyd_slot)]:
        command = [
            str(compiler),
            "/nologo",
            "/target:winexe",
            "/platform:x64",
            "/main:LiveSmoke",
            f'/out:{apps[app] / "LiveSmoke.exe"}',
        ]
        if app == "spicy":
            command += ["/define:SPICY"]
        command += [
            "/reference:" + name + ".dll"
            for name in [
                "System.Windows.Forms",
                "System.Drawing",
                "System.Web.Extensions",
                "System.Core",
                "System.Net.Http",
            ]
        ]
        command += (
            [str(p) for p in sorted((ROOT / "apps" / app / "src").glob("*.cs"))]
            + [str(p) for p in sorted((ROOT / "shared/native").glob("*.cs"))]
            + [str(ROOT / "tests/LiveSmoke.cs")]
        )
        subprocess.run(command, check=True)
        env = dict(
            os.environ,
            TRACKER_SUITE_DATA=str(profiles),
            SUITE_SERVER=server,
            SUITE_SLOT=slot,
            SUITE_REPORT=str(stage / f"{app}.txt"),
        )
        process = subprocess.Popen(
            [str(apps[app] / "LiveSmoke.exe")],
            env=env,
            cwd=os.environ["TEMP"],
            creationflags=subprocess.CREATE_NO_WINDOW,
        )
        processes.append((app, process))
    success = True
    for app, process in processes:
        code = wait(process, 250)
        report = (
            (stage / f"{app}.txt").read_text()
            if (stage / f"{app}.txt").exists()
            else "No test report"
        )
        print(report, flush=True)
        success &= code == 0
    config = json.loads((ROOT / "apps/archipelago/src/APSettings.defaults.json").read_text())
    config["archipelago_connection_data"]["url"] = server
    config["games"] = [
        {"slot": args.spicy_slot, "game": "SM64: Spicy Mycena 64"},
        {"slot": args.ttyd_slot, "game": "Paper Mario: The Thousand-Year Door"},
    ]
    (profiles / "archipelago").mkdir(parents=True, exist_ok=True)
    (profiles / "archipelago/APSettings.json").write_text(json.dumps(config))
    env = dict(os.environ, TRACKER_SUITE_DATA=str(profiles), SUITE_SMOKE="live")
    process = subprocess.Popen(
        [
            str(apps["archipelago"] / "ArchipelagoTracker.exe"),
            "--log-file",
            str(stage / "main.log"),
            "--",
            "--self-test",
        ],
        env=env,
        cwd=os.environ["TEMP"],
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    code = wait(process, 140)
    report = json.loads((profiles / "archipelago/validation.json").read_text())
    print(report["message"], flush=True)
    success &= code == 0 and report["ok"]
    result = {"ok": success, "folder": str(stage)}
    (ROOT / "build/live-verification.json").write_text(json.dumps(result, indent=2))
    print("Evidence:", stage, flush=True)
    if not success:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
