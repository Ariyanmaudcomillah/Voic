#!/usr/bin/env python3
"""
Validates repository structure, JSON manifest, XML/XAML/csproj/manifest well-formedness,
GitHub Actions YAML basic syntax, asset existence, and binary headers.
"""

import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


def find_workflows_dir(root: Path) -> Path | None:
    for candidate in (root.parent / ".github/workflows", root / ".github/workflows"):
        if candidate.is_dir():
            return candidate
    return None


def check_required_files(root: Path) -> list[str]:
    required = [
        "UniversalVoiceTyping.sln",
        "LICENSE",
        "README.md",
        ".gitignore",
        "models/model-manifest.json",
        "installer/UniversalVoiceTyping.iss",
        "docs/BUILD.md",
        "docs/WINDOWS-COMPATIBILITY.md",
        "docs/MODEL-LICENSES.md",
        "docs/THIRD-PARTY-NOTICES.md",
        "docs/USER-GUIDE-BN.md",
        "docs/TEST-REPORT.md",
        "src/UniversalVoiceTyping.Engine/CMakeLists.txt",
        "src/UniversalVoiceTyping.Engine/include/uvt_engine.h",
        "src/UniversalVoiceTyping.App/UniversalVoiceTyping.App.csproj",
        "src/UniversalVoiceTyping.App/app.manifest",
        "src/UniversalVoiceTyping.App/App.xaml",
        "src/UniversalVoiceTyping.App/MainWindow.xaml",
        "src/UniversalVoiceTyping.App/Assets/DeveloperPortrait/developer-portrait.jpg",
        "src/UniversalVoiceTyping.App/Assets/Icons/app-icon.ico",
        "src/UniversalVoiceTyping.App/Assets/Images/app-logo.png",
        "src/UniversalVoiceTyping.Tests/UniversalVoiceTyping.Tests.csproj",
    ]
    errors = []
    for rel in required:
        if not (root / rel).is_file():
            errors.append(f"Missing required file: {rel}")

    wf_dir = find_workflows_dir(root)
    if wf_dir is None:
        errors.append("Missing .github/workflows directory in repository root or project root")
    else:
        for wf_name in ("build-windows.yml", "test.yml", "release.yml"):
            if not (wf_dir / wf_name).is_file():
                errors.append(f"Missing workflow file: {wf_dir / wf_name}")
    return errors


def check_xml_files(root: Path) -> list[str]:
    errors = []
    non_framework_tags = {
        "ScaleTransform", "RotateTransform", "TranslateTransform", "SkewTransform",
        "TransformGroup", "SolidColorBrush", "LinearGradientBrush", "GradientStop",
    }
    for ext in ("*.xaml", "*.csproj", "*.manifest"):
        for path in root.rglob(ext):
            try:
                tree = ET.parse(path)
            except ET.ParseError as exc:
                errors.append(f"XML parse error in {path.relative_to(root)}: {exc}")
                continue

            if path.suffix.lower() == ".xaml":
                xaml_ns = "http://schemas.microsoft.com/winfx/2006/xaml"
                freezable_names = set()
                setter_targets = []
                for elem in tree.iter():
                    local_tag = elem.tag.split("}")[-1]
                    x_name = elem.attrib.get(f"{{{xaml_ns}}}Name") or elem.attrib.get("Name")
                    if x_name and local_tag in non_framework_tags:
                        freezable_names.add(x_name)
                    if local_tag == "Setter" and "TargetName" in elem.attrib:
                        setter_targets.append(elem.attrib["TargetName"])
                for tgt in setter_targets:
                    if tgt in freezable_names:
                        errors.append(
                            f"WPF MC4111 risk in {path.relative_to(root)}: Setter TargetName='{tgt}' targets a Freezable transform/brush instead of a FrameworkElement."
                        )
    return errors


def check_manifest(root: Path) -> list[str]:
    errors = []
    mpath = root / "models/model-manifest.json"
    try:
        data = json.loads(mpath.read_text(encoding="utf-8"))
    except Exception as exc:
        return [f"Failed to parse model-manifest.json: {exc}"]

    langs = [l["code"] for l in data.get("supportedLanguages", [])]
    if sorted(langs) != ["ar", "bn", "en", "ur"]:
        errors.append(f"Expected 4 supported languages [ar, bn, en, ur], got {langs}")

    models = data.get("models", [])
    if not models:
        errors.append("Manifest contains zero models")
    shared_count = 0
    valid_lang_set = {"ar", "bn", "en", "ur"}
    for m in models:
        supported = m.get("supportedLanguageCodes", [])
        if not supported or not set(supported).issubset(valid_lang_set):
            errors.append(f"Model {m.get('id')} has invalid supportedLanguageCodes: {supported}")
        if m.get("isSharedMultilingual"):
            if set(supported) != valid_lang_set:
                errors.append(f"Shared model {m.get('id')} must support all 4 languages, got {supported}")
            shared_count += 1
        if not (m.get("sha256") or m.get("sha1")):
            errors.append(f"Model {m.get('id')} lacks checksum")
    if shared_count == 0:
        errors.append("Manifest must include at least one shared multilingual model covering all 4 languages")
    return errors


def check_assets(root: Path) -> list[str]:
    errors = []
    ico_dir = root / "src/UniversalVoiceTyping.App/Assets/Icons"
    for ico in ico_dir.glob("*.ico"):
        b = ico.read_bytes()
        if len(b) < 22 or b[:4] != b"\x00\x00\x01\x00":
            errors.append(f"Invalid ICO header in {ico.name}")
    portrait = root / "src/UniversalVoiceTyping.App/Assets/DeveloperPortrait/developer-portrait.jpg"
    if portrait.exists():
        b = portrait.read_bytes()
        if not b.startswith(b"\xff\xd8"):
            errors.append("Developer portrait is not a valid JPEG")
    return errors


def check_workflows(root: Path) -> list[str]:
    errors = []
    wf_dir = find_workflows_dir(root)
    if wf_dir is None:
        return ["Cannot validate workflows: .github/workflows directory not found"]
    for yml in wf_dir.glob("*.yml"):
        text = yml.read_text(encoding="utf-8")
        if "\t" in text:
            errors.append(f"Tab character found in YAML {yml.name} (YAML forbids tabs)")
        for required_key in ("name:", "on:", "jobs:"):
            if not re.search(rf"^{required_key}", text, re.MULTILINE):
                errors.append(f"Missing top-level '{required_key}' in {yml.name}")
    return errors


def main() -> int:
    root = Path(__file__).resolve().parent.parent
    all_errors = []
    all_errors.extend(check_required_files(root))
    all_errors.extend(check_xml_files(root))
    all_errors.extend(check_manifest(root))
    all_errors.extend(check_assets(root))
    all_errors.extend(check_workflows(root))

    if all_errors:
        for err in all_errors:
            print("ERROR:", err, file=sys.stderr)
        return 1

    print("Repository validation PASSED: all manifests, XML/XAML, assets, and workflows are valid.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
