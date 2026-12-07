from pathlib import Path
import hashlib
import zipfile

ROOT = Path(__file__).resolve().parents[1]
ALLOWED = ["apps", "shared", "data", "scripts", "tests", "docs", ".github"]
FILES = [
    "README.md",
    "LICENSE.txt",
    "THIRD_PARTY_NOTICES.md",
    "CONTRIBUTING.md",
    "VERSION",
    ".gitignore",
    ".editorconfig",
    ".clang-format",
]


def source_files():
    files = [ROOT / name for name in FILES]
    for name in ALLOWED:
        files.extend(
            p
            for p in (ROOT / name).rglob("*")
            if p.is_file()
            and not any(part in {"__pycache__", ".godot", ".runtime"} for part in p.parts)
            and p.suffix not in {".pyc", ".exe", ".dll", ".pck", ".log"}
        )
    return sorted(files)


def main():
    version = (ROOT / "VERSION").read_text().strip()
    (ROOT / "dist").mkdir(exist_ok=True)
    archive = ROOT / "dist" / f"ArchipelagoTrackerSuite-{version}-source.zip"
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as package:
        for path in source_files():
            package.write(path, "ArchipelagoTrackerSuite/" + path.relative_to(ROOT).as_posix())
    entries = [
        hashlib.sha256(p.read_bytes()).hexdigest() + "  " + p.name
        for p in sorted((ROOT / "dist").glob("*.zip"))
    ]
    (ROOT / "dist/SHA256SUMS.txt").write_text("\n".join(entries) + "\n")
    print(archive)


if __name__ == "__main__":
    main()
