"""Shared rules for read-only inspection. No checkout, reset or branch selection."""
from __future__ import annotations

import hashlib
import json
import re
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LOCAL = ROOT / "local"


class Invalid(ValueError):
    """Missing, inconsistent or ambiguous input. Never turn this into a pass."""


def require(condition, message):
    if not condition:
        raise Invalid(message)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def digest(path):
    stream = hashlib.sha256()
    with path.open("rb") as fp:
        for chunk in iter(lambda: fp.read(1024 * 1024), b""):
            stream.update(chunk)
    return stream.hexdigest().upper()


def check_hash(path, expected):
    value = digest(path)
    require(value == str(expected).upper(), f"摘要不匹配 {path}")
    return value


def unique(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, f"重复 JSON 字段 {key}")
        result[key] = value
    return result


def load(path):
    return json.loads(read(path), object_pairs_hook=unique)


def local(value, root=LOCAL):
    """A manifest may name evidence under its own local/ only, including absolute paths."""
    home = root.resolve()
    require(home == root.absolute() and home.name == "local", f"证据目录不可重定向 {root}")
    path = (root / value).resolve()
    require(path.is_relative_to(home), f"证据路径超出 {root} 范围")
    return path


def rel(path):
    return path.relative_to(LOCAL).as_posix()


def git(*args, root=ROOT):
    proc = subprocess.run(["git", "--no-optional-locks", "-c", "core.quotepath=false",
                           "-C", str(root), *args], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if args[:2] == ("merge-base", "--is-ancestor") and proc.returncode == 1:
        raise Invalid(f"提交 {args[2]} 不在 {args[3]} 的历史中")
    require(not proc.returncode, proc.stderr.decode("utf-8", "replace").strip() or f"Git {args[0]} 失败")
    return proc.stdout.decode("utf-8").rstrip("\r\n")


def revision(value):
    require(isinstance(value, str) and re.fullmatch("[0-9a-f]{40}", value), "需要完整小写提交 SHA")
    require(git("cat-file", "-t", value) == "commit", f"不是提交 {value}")
    return value


def changes(base, head):
    """Include reverted changes and both paths of a rename, including merge resolutions."""
    revision(base)
    revision(head)
    git("merge-base", "--is-ancestor", base, head)
    history = git("log", "--format=", "--diff-merges=first-parent", "--no-renames",
                  "--name-only", "-z", f"{base}..{head}", "--")
    return sorted(set(filter(None, history.split("\0"))))


def docs_only(path):
    return path in ("README.md", "AGENTS.md") or (
        path.startswith("docs/") and path.endswith((".md", ".txt")))


def unity_only(paths):
    # Keep exclusions for both sides of historical moves. src/Host is always outside the Unity-only scope.
    return bool(paths) and all(
        (p.startswith("unity/Assets/_Project/") or p == "tools/unity.ps1" or docs_only(p))
        and not p.removesuffix(".meta").endswith(("/MoonhookTrace.cs", "/PackFiles.cs", "/InstalledPacks.cs", "/DraftText.cs",
                                                   ".asmdef", ".asmref")) for p in paths
    )
