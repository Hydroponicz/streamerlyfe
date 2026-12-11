#!/usr/bin/env python3
"""
Downloads the local AI that ships inside the game into ai/ (or --dest):

  ai/llm/       llama.cpp llama-server   (Windows: Vulkan build, also runs on CPU)
  ai/whisper/   whisper.cpp whisper-server
  ai/piper/     Piper text to speech
  ai/models/    the LLM (.gguf) and the speech recognition model (ggml-*.bin)
  ai/voices/    Piper voice model(s); voices.txt (kept in git) picks a speaker per NPC
  ai/licenses/  license texts, plus THIRD_PARTY_NOTICES.txt

Every download is pinned to a release / commit and checked against a SHA-256 below, so a build
always ships exactly these bytes. Downloads are cached in .ai-cache/ next to this repo.

Usage:
  python tools/fetch_ai.py                      # Windows files (for the shipped game)
  python tools/fetch_ai.py --platform linux --whisper-bin path/to/whisper-server
                                                # Linux files, for development only
  python tools/fetch_ai.py --model qwen3-4b-instruct-2507

Python 3.8+, standard library only.
"""
import argparse
import hashlib
import json
import os
import shutil
import sys
import tarfile
import tempfile
import urllib.request
import zipfile
from fnmatch import fnmatch
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

LLAMA_TAG = "b13086"
WHISPER_TAG = "v1.9.2"
PIPER_TAG = "2023.11.14-2"
HF_WHISPER_REV = "5359861c739e955e79d9a303bcbc70fb988958b1"
HF_VOICES_REV = "b955d4c0b44d917ff51af8cd5710545f874ccc54"

GH = "https://github.com"
RAW = "https://raw.githubusercontent.com"
HF = "https://huggingface.co"

# name -> (url, sha256, size in bytes or None)
MODELS = {
    # Official Qwen GGUF. Hybrid thinking model; the game turns thinking off.
    "qwen3-4b": dict(
        url=f"{HF}/Qwen/Qwen3-4B-GGUF/resolve/bc640142c66e1fdd12af0bd68f40445458f3869b/Qwen3-4B-Q4_K_M.gguf",
        sha256="7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5",
        license_url=f"{HF}/Qwen/Qwen3-4B-GGUF/resolve/bc640142c66e1fdd12af0bd68f40445458f3869b/LICENSE",
        notice="Qwen3-4B (Q4_K_M GGUF) by the Qwen team, Alibaba Cloud. Apache License 2.0. https://huggingface.co/Qwen/Qwen3-4B-GGUF",
    ),
    # July 2025 instruct-only update of the same model (no thinking mode), quantized by Unsloth.
    "qwen3-4b-instruct-2507": dict(
        url=f"{HF}/unsloth/Qwen3-4B-Instruct-2507-GGUF/resolve/a06e946bb6b655725eafa393f4a9745d460374c9/Qwen3-4B-Instruct-2507-Q4_K_M.gguf",
        sha256="3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597",
        license_url=f"{HF}/Qwen/Qwen3-4B-GGUF/resolve/bc640142c66e1fdd12af0bd68f40445458f3869b/LICENSE",
        notice="Qwen3-4B-Instruct-2507 by the Qwen team, Alibaba Cloud (GGUF Q4_K_M by Unsloth). Apache License 2.0. https://huggingface.co/Qwen/Qwen3-4B-Instruct-2507",
    ),
}
DEFAULT_MODEL = "qwen3-4b-instruct-2507"

COMMON = [
    dict(name="whisper model", url=f"{HF}/ggerganov/whisper.cpp/resolve/{HF_WHISPER_REV}/ggml-base.en.bin",
         sha256="a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002", dest="models/ggml-base.en.bin"),
    dict(name="voice", url=f"{HF}/rhasspy/piper-voices/resolve/{HF_VOICES_REV}/en/en_US/libritts_r/medium/en_US-libritts_r-medium.onnx",
         sha256="10bb85e071d616fcf4071f369f1799d0491492ab3c5d552ec19fb548fac13195", dest="voices/en_US-libritts_r-medium.onnx"),
    dict(name="voice config", url=f"{HF}/rhasspy/piper-voices/resolve/{HF_VOICES_REV}/en/en_US/libritts_r/medium/en_US-libritts_r-medium.onnx.json",
         sha256="b471dc60d2d8335e819c393d196d6fbf792817f40051257b269878505bc9afb3", dest="voices/en_US-libritts_r-medium.onnx.json"),
    dict(name="voice model card", url=f"{HF}/rhasspy/piper-voices/resolve/{HF_VOICES_REV}/en/en_US/libritts_r/medium/MODEL_CARD",
         sha256="0ccde6927e5bb4d743f4ea39618a9387ba18cca3351220a8a9cfdbc68b30fcb9", dest="licenses/piper-voice-libritts_r-MODEL_CARD.txt"),
]

LICENSES = [
    ("llama.cpp-LICENSE.txt", f"{RAW}/ggml-org/llama.cpp/{LLAMA_TAG}/LICENSE"),
    ("whisper.cpp-LICENSE.txt", f"{RAW}/ggml-org/whisper.cpp/{WHISPER_TAG}/LICENSE"),
    ("piper-LICENSE.txt", f"{RAW}/rhasspy/piper/{PIPER_TAG}/LICENSE.md"),
    ("espeak-ng-COPYING.txt", f"{RAW}/espeak-ng/espeak-ng/1.51/COPYING"),
]

# Archives: where to put which members. "strip" removes that leading folder from member paths.
PLATFORMS = {
    "windows": [
        dict(name="llama.cpp", url=f"{GH}/ggml-org/llama.cpp/releases/download/{LLAMA_TAG}/llama-{LLAMA_TAG}-bin-win-vulkan-x64.zip",
             sha256="37ae2aff34a27de00015ff3467685666a5855afb025069c78fb42674cfc1c055", dest="llm", strip="",
             keep=["llama-server.exe", "*.dll", "LICENSE*"]),
        dict(name="whisper.cpp", url=f"{GH}/ggml-org/whisper.cpp/releases/download/{WHISPER_TAG}/whisper-bin-x64.zip",
             sha256="49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a", dest="whisper", strip="Release/",
             keep=["whisper-server.exe", "whisper.dll", "ggml*.dll"]),
        dict(name="piper", url=f"{GH}/rhasspy/piper/releases/download/{PIPER_TAG}/piper_windows_amd64.zip",
             sha256="f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea", dest="piper", strip="piper/",
             keep=["piper.exe", "*.dll", "espeak-ng-data/*"]),
    ],
    "linux": [
        dict(name="llama.cpp", url=f"{GH}/ggml-org/llama.cpp/releases/download/{LLAMA_TAG}/llama-{LLAMA_TAG}-bin-ubuntu-x64.tar.gz",
             sha256="9cba544dd6316629bb260228eabbe6a548150c8c53cf5e528116c1b88cadb7bc", dest="llm", strip=f"llama-{LLAMA_TAG}/",
             keep=["llama-server", "lib*.so*", "LICENSE*"]),
        dict(name="piper", url=f"{GH}/rhasspy/piper/releases/download/{PIPER_TAG}/piper_linux_x86_64.tar.gz",
             sha256="a50cb45f355b7af1f6d758c1b360717877ba0a398cc8cbe6d2a7a3a26e225992", dest="piper", strip="piper/",
             keep=["piper", "lib*.so*", "espeak-ng-data/*"]),
    ],
}

# The Microsoft Visual C++ runtime that llama.cpp, whisper.cpp and Piper are built against. Not
# every PC has it installed, so it is copied next to each program (app-local deployment).
VC_RUNTIME = ["msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll"]


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def download(url, cache, sha256=None):
    cache.mkdir(parents=True, exist_ok=True)
    name = url.rsplit("/", 1)[-1]
    name = f"{sha256[:12] if sha256 else hashlib.sha1(url.encode()).hexdigest()[:12]}-{name}"
    path = cache / name
    if path.exists() and (not sha256 or sha256_of(path) == sha256):
        return path
    tmp = path.with_suffix(path.suffix + ".part")
    print(f"  downloading {url}")
    req = urllib.request.Request(url, headers={"User-Agent": "fetch-ai-script"})
    with urllib.request.urlopen(req) as resp, open(tmp, "wb") as out:
        total = int(resp.headers.get("Content-Length") or 0)
        done = 0
        while True:
            chunk = resp.read(1 << 20)
            if not chunk:
                break
            out.write(chunk)
            done += len(chunk)
            if total and sys.stdout.isatty():
                print(f"\r    {done >> 20} / {total >> 20} MB", end="", flush=True)
    if total and sys.stdout.isatty():
        print()
    if sha256:
        got = sha256_of(tmp)
        if got != sha256:
            tmp.unlink()
            raise SystemExit(f"SHA-256 mismatch for {url}\n  expected {sha256}\n  got      {got}")
    tmp.replace(path)
    return path


def extract(archive, spec, dest_root):
    dest = dest_root / spec["dest"]
    if dest.exists():
        shutil.rmtree(dest)
    dest.mkdir(parents=True)
    strip = spec["strip"]
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        if archive.name.endswith(".zip"):
            with zipfile.ZipFile(archive) as z:
                z.extractall(tmp)
        else:
            with tarfile.open(archive) as t:
                if hasattr(tarfile, "data_filter"):
                    t.extractall(tmp, filter="data")
                else:
                    for m in t.getmembers():
                        if m.name.startswith("/") or ".." in Path(m.name).parts:
                            raise SystemExit(f"unsafe path in {archive.name}: {m.name}")
                    t.extractall(tmp)
        count = 0
        for p in sorted(tmp.rglob("*")):
            rel = p.relative_to(tmp).as_posix()
            if strip and not rel.startswith(strip):
                continue
            rel = rel[len(strip):]
            if not rel or p.is_dir() and not p.is_symlink():
                continue
            if not any(fnmatch(rel, k) for k in spec["keep"]):
                continue
            out = dest / rel
            out.parent.mkdir(parents=True, exist_ok=True)
            if p.is_symlink():
                os.symlink(os.readlink(p), out)
            else:
                shutil.copy2(p, out)
            count += 1
    if count == 0:
        raise SystemExit(f"nothing extracted from {archive.name}: has the archive layout changed?")
    print(f"  {spec['name']}: {count} files -> {dest}")


def copy_vc_runtime(dest_root, vc_dir):
    src = Path(vc_dir) if vc_dir else (Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32" if os.name == "nt" else None)
    if src is None or not all((src / d).exists() for d in VC_RUNTIME):
        print("\nWARNING: the Visual C++ runtime DLLs were not copied. Without them the AI fails on PCs that\n"
              "do not have the 'Microsoft Visual C++ Redistributable' installed. Run this script on Windows,\n"
              "or pass --vc-runtime DIR (a folder holding " + ", ".join(VC_RUNTIME) + ").")
        return False
    for folder in ("llm", "whisper", "piper"):
        for d in VC_RUNTIME:
            shutil.copy2(src / d, dest_root / folder / d)
    print(f"  Visual C++ runtime copied from {src}")
    return True


def write_notices(dest_root, model_key, plat):
    lic = dest_root / "licenses"
    lic.mkdir(parents=True, exist_ok=True)
    model = MODELS[model_key]
    lines = [
        "Third-party software and models shipped in this ai/ folder",
        "=" * 60,
        "",
        f"* llama.cpp {LLAMA_TAG} (llama-server) - MIT License - https://github.com/ggml-org/llama.cpp  [llama.cpp-LICENSE.txt]",
        f"* whisper.cpp {WHISPER_TAG} (whisper-server) - MIT License - https://github.com/ggml-org/whisper.cpp  [whisper.cpp-LICENSE.txt]",
        f"* Piper {PIPER_TAG} - MIT License - https://github.com/rhasspy/piper  [piper-LICENSE.txt]",
        "    Piper uses ONNX Runtime (MIT, https://github.com/microsoft/onnxruntime) and piper-phonemize (MIT),",
        "    and espeak-ng (GPL-3.0-or-later). espeak-ng runs inside Piper, a separate program the game starts;",
        "    its source code is available at https://github.com/espeak-ng/espeak-ng  [espeak-ng-COPYING.txt]",
        f"* {model['notice']}  [Qwen-LICENSE.txt]",
        f"* whisper base.en model - OpenAI Whisper, MIT License - https://github.com/openai/whisper",
        "* Piper voice en_US-libritts_r-medium - trained on LibriTTS-R, CC BY 4.0 - http://www.openslr.org/141/",
        "    [piper-voice-libritts_r-MODEL_CARD.txt]",
    ]
    if plat == "windows":
        lines.append("* Microsoft Visual C++ runtime DLLs (msvcp140, vcruntime140, vcruntime140_1) - Microsoft Visual C++ Redistributable license")
    if plat == "windows":
        lines.append("* llama.cpp's Windows build includes the LLVM OpenMP runtime (libomp.dll) - see LICENSE-LLVM-OpenMP in ai/llm")
    (lic / "THIRD_PARTY_NOTICES.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    for name, url in LICENSES + [("Qwen-LICENSE.txt", model["license_url"])]:
        path = download(url, Path(ARGS.cache) / "licenses")
        shutil.copy2(path, lic / name)


def main():
    global ARGS
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--platform", choices=sorted(PLATFORMS), default="windows")
    ap.add_argument("--model", choices=sorted(MODELS), default=DEFAULT_MODEL)
    ap.add_argument("--dest", default=str(ROOT / "ai"))
    ap.add_argument("--cache", default=str(ROOT / ".ai-cache"))
    ap.add_argument("--vc-runtime", help="Windows: folder with the Visual C++ runtime DLLs (default: System32 when run on Windows)")
    ap.add_argument("--whisper-bin", help="Linux: a whisper-server you built yourself (whisper.cpp has no Linux release build)")
    ARGS = ap.parse_args()

    dest = Path(ARGS.dest)
    cache = Path(ARGS.cache)
    dest.mkdir(parents=True, exist_ok=True)
    (dest / ".gdignore").touch()
    print(f"Fetching the bundled AI for {ARGS.platform} into {dest}")

    for spec in PLATFORMS[ARGS.platform]:
        extract(download(spec["url"], cache, spec["sha256"]), spec, dest)

    if ARGS.platform == "linux":
        wdir = dest / "whisper"
        if wdir.exists():
            shutil.rmtree(wdir)
        if ARGS.whisper_bin:
            wdir.mkdir(parents=True)
            shutil.copy2(ARGS.whisper_bin, wdir / "whisper-server")
            print(f"  whisper-server copied from {ARGS.whisper_bin}")
        else:
            print("  whisper.cpp: no Linux release build; pass --whisper-bin to include speech recognition")

    model = MODELS[ARGS.model]
    models = dest / "models"
    models.mkdir(exist_ok=True)
    for old in models.glob("*.gguf"):
        old.unlink()
    for spec in [dict(name="LLM", url=model["url"], sha256=model["sha256"], dest="models/" + model["url"].rsplit("/", 1)[-1])] + COMMON:
        path = download(spec["url"], cache, spec["sha256"])
        out = dest / spec["dest"]
        out.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, out)
        print(f"  {spec['name']}: {out.name}")

    cast = ROOT / "ai" / "voices" / "voices.txt"  # kept in git: which speaker each NPC uses
    if cast.exists() and cast.resolve() != (dest / "voices" / "voices.txt").resolve():
        shutil.copy2(cast, dest / "voices" / "voices.txt")

    vc_ok = copy_vc_runtime(dest, ARGS.vc_runtime) if ARGS.platform == "windows" else True
    write_notices(dest, ARGS.model, ARGS.platform)

    manifest = dict(platform=ARGS.platform, model=ARGS.model, llama_cpp=LLAMA_TAG, whisper_cpp=WHISPER_TAG, piper=PIPER_TAG,
                    vc_runtime=vc_ok)
    (dest / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    size = sum(f.stat().st_size for f in dest.rglob("*") if f.is_file() and not f.is_symlink())
    print(f"Done: {size / (1 << 30):.2f} GB in {dest}")


ARGS = None
if __name__ == "__main__":
    main()
