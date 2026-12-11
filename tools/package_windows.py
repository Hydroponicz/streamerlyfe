#!/usr/bin/env python3
"""
Puts the bundled AI next to an exported Windows build and checks that nothing is missing.

  python tools/package_windows.py build/windows/StreamerLyfe.exe [--zip]

Export the game from Godot first (Project > Export > Windows Desktop), and fill ai/ with
`python tools/fetch_ai.py` (run on Windows so the Visual C++ runtime gets copied too).
Python 3.8+, standard library only.
"""
import argparse
import json
import shutil
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VC_RUNTIME = ["msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll"]
STORE_ONLY = {".gguf", ".bin", ".onnx", ".zip", ".pck"}  # already compressed or incompressible


def check_ai(ai, allow_missing_vc):
    problems = []
    manifest = ai / "manifest.json"
    if not manifest.exists():
        problems.append("ai/manifest.json is missing: run tools/fetch_ai.py first")
    elif json.loads(manifest.read_text()).get("platform") != "windows":
        problems.append("ai/ holds the Linux build: run tools/fetch_ai.py (without --platform linux)")
    for rel in ["llm/llama-server.exe", "whisper/whisper-server.exe", "piper/piper.exe", "piper/espeak-ng-data",
                "models/ggml-base.en.bin", "voices/voices.txt", "licenses/THIRD_PARTY_NOTICES.txt"]:
        if not (ai / rel).exists():
            problems.append(f"missing ai/{rel}")
    if not list((ai / "models").glob("*.gguf")):
        problems.append("no .gguf model in ai/models")
    if not list((ai / "voices").glob("*.onnx")):
        problems.append("no .onnx voice in ai/voices")
    missing_vc = [f"ai/{d}/{f}" for d in ("llm", "whisper", "piper") for f in VC_RUNTIME if not (ai / d / f).exists()]
    if missing_vc and not allow_missing_vc:
        problems.append("Visual C++ runtime missing (" + ", ".join(missing_vc[:3]) + ", ...): run tools/fetch_ai.py on Windows "
                        "or with --vc-runtime, or pass --allow-missing-vc to ship without it")
    return problems


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("exe", help="the exported game .exe")
    ap.add_argument("--ai", default=str(ROOT / "ai"), help="the ai/ folder to ship (default: the repo's)")
    ap.add_argument("--zip", action="store_true", help="also zip the whole build folder")
    ap.add_argument("--allow-missing-vc", action="store_true")
    args = ap.parse_args()

    exe = Path(args.exe).resolve()
    ai = Path(args.ai).resolve()
    if not exe.is_file() or exe.suffix.lower() != ".exe":
        sys.exit(f"not an exported .exe: {exe}")
    out_dir = exe.parent
    if not any(out_dir.glob("data_*")) and not exe.with_suffix(".pck").exists():
        print(f"warning: no data_* folder or .pck next to {exe.name}; is this a complete Godot .NET export?")

    problems = check_ai(ai, args.allow_missing_vc)
    if problems:
        sys.exit("Cannot package:\n  " + "\n  ".join(problems))

    dest = out_dir / "ai"
    if dest.exists():
        shutil.rmtree(dest)
    shutil.copytree(ai, dest, symlinks=False, ignore=shutil.ignore_patterns(".gdignore", "README.md"))
    size = sum(f.stat().st_size for f in dest.rglob("*") if f.is_file())
    print(f"Copied the bundled AI to {dest} ({size / (1 << 30):.2f} GB)")

    if args.zip:
        zpath = out_dir.parent / f"{exe.stem}-windows.zip"
        with zipfile.ZipFile(zpath, "w", allowZip64=True) as z:
            for f in sorted(out_dir.rglob("*")):
                if f.is_file():
                    method = zipfile.ZIP_STORED if f.suffix.lower() in STORE_ONLY else zipfile.ZIP_DEFLATED
                    z.write(f, Path(out_dir.name) / f.relative_to(out_dir), compress_type=method)
        print(f"Wrote {zpath} ({zpath.stat().st_size / (1 << 30):.2f} GB)")


if __name__ == "__main__":
    main()
