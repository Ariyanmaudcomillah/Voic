#!/usr/bin/env python3
"""
Developer-only utility to inspect downloaded Whisper GGML model binaries
and verify file sizes + SHA-256 / SHA-1 checksums against models/model-manifest.json.
Not required at runtime by end users.
"""

import argparse
import hashlib
import json
from pathlib import Path


def hash_file(path: Path, algo: str) -> str:
    h = hashlib.new(algo)
    with path.open("rb") as f:
        while chunk := f.read(1024 * 1024):
            h.update(chunk)
    return h.hexdigest().lower()


def main() -> int:
    parser = argparse.ArgumentParser(description="Inspect local Whisper GGML models against manifest.")
    parser.add_argument("--manifest", default="models/model-manifest.json", help="Path to model-manifest.json")
    parser.add_argument("--models-dir", default="models", help="Directory containing downloaded .bin files")
    args = parser.parse_args()

    manifest = json.loads(Path(args.manifest).read_text(encoding="utf-8"))
    models_dir = Path(args.models_dir)

    print(f"Engine: {manifest['engine']} (recommended tag: {manifest['recommendedWhisperCppTag']})")
    print("Supported languages:", ", ".join(f"{l['code']} ({l['nativeName']})" for l in manifest["supportedLanguages"]))
    print("-" * 72)

    for m in manifest["models"]:
        fpath = models_dir / m["fileName"]
        if not fpath.exists():
            print(f"[NOT DOWNLOADED] {m['fileName']} ({m['expectedSizeBytes']:,} bytes)")
            continue
        size = fpath.stat().st_size
        magic = fpath.read_bytes()[:4]
        magic_ok = magic in (b"lmgg", b"tjgg", b"GGUF")
        if m.get("sha256"):
            actual = hash_file(fpath, "sha256")
            hash_ok = actual == m["sha256"].lower()
            algo = "SHA-256"
        else:
            actual = hash_file(fpath, "sha1")
            hash_ok = actual == m["sha1"].lower()
            algo = "SHA-1"
        status = "OK" if (size == m["expectedSizeBytes"] and magic_ok and hash_ok) else "CORRUPT/MISMATCH"
        print(f"[{status}] {m['fileName']} | size={size:,} | magic={magic!r} | {algo}={actual[:16]}...")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
