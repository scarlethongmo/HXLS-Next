"""Opt-in serial capture. All comparisons and worker checks are offline."""
from __future__ import annotations

from contextlib import contextmanager, nullcontext
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

from common import (LOCAL, ROOT, check_hash, digest, docs_only, git, local, read, rel, require)
from evidence import CURRENT_SCHEMA, failed_source, steps_for
from reporting import directory
from results import core_output, inspection_summary, tests
from traces import contact_replay, inspect_views, previews, same_rows
from workflow import registered
from workspace import assert_state, build_hashes, preflight, unlinked

TASKS = {
    "Test": ["Test"], "Build": ["Build"], "Smoke": ["Smoke"], "Preview": ["Preview"],
    "Headless": ["Studio", "-Headless"], "Studio": ["Studio"],
    "English": ["Studio", "-English", "-StudioWidth", "960", "-StudioHeight", "600"],
    "zh960": ["Actions", "-StudioWidth", "960", "-StudioHeight", "600"],
    "en1440": ["Actions", "-English"],
}
POWERSHELL = ["pwsh", "-NoProfile", "-NonInteractive"]


@contextmanager
def unity_lock():
    """Share the existing Windows mutex with the Unity worker cards."""
    import ctypes
    from ctypes import wintypes
    win = ctypes.WinDLL("kernel32", use_last_error=True)
    win.CreateMutexW.argtypes = [wintypes.LPVOID, wintypes.BOOL, wintypes.LPCWSTR]
    win.CreateMutexW.restype = wintypes.HANDLE
    win.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    win.ReleaseMutex.argtypes = win.CloseHandle.argtypes = [wintypes.HANDLE]
    handle = win.CreateMutexW(None, False, r"Local\HXLS-Next-Acceptance-Unity")
    require(handle, "无法取得验收互斥量")
    held = False
    try:
        held = win.WaitForSingleObject(handle, 0) in (0, 0x80)
        require(held, "其他验收正在运行，不终止进程")
        yield
    finally:
        if held:
            win.ReleaseMutex(handle)
        win.CloseHandle(handle)


def idle():
    result = subprocess.run([*POWERSHELL, "-Command",
                             "if (Get-Process Unity,HxlsNext -ErrorAction SilentlyContinue) { exit 1 }"])
    require(result.returncode == 0, "Unity 或普通窗口占用中，不终止进程")


def prepare(proposal, branch, reuse=None, sha=None):
    tools = Path(__file__).parent
    inputs = sorted(tools.glob("*.py")) + [tools / "runtime.json", ROOT / "tools/check.ps1"]
    version = hashlib.sha256("".join(digest(p) for p in inputs).encode()).hexdigest().upper()
    report = {"Schema": CURRENT_SCHEMA, "Tree": str(ROOT), "Branch": branch, "Head": proposal["head"],
              "Main": git("rev-parse", "refs/heads/main"), "Base": proposal["base"],
              "Plan": proposal, "Level": proposal["level"], "Narrow": proposal["narrow"],
              "ExtraViews": proposal["extraViews"], "ScriptSHA256": digest(Path(__file__)),
              "ChecksSHA256": version, "Steps": [], "TraceSHA256": {}, "Review": [], "Error": None,
              "CleanAfter": False, "ExitCode": 1, "Result": "FAIL"}
    report["MetaCount"] = preflight(report, registered())
    sequence = steps_for(report["Level"], report["Narrow"], report["ExtraViews"], bool(reuse))
    require(bool(sha) == bool(reuse), "补验必须同时指定失败报告和摘要")
    if reuse:
        require("Test" in sequence, "仅 Unity 及以上级别可沿用已通过的 Core")
        check_hash(reuse, sha)
        old, touched, log, trace = failed_source(reuse, report, live=True)
        reference = local("moonhook-core.trace")
        if reference.exists():
            check_hash(reference, digest(trace))
        contact = local("contact-core.trace")
        if contact.exists():
            check_hash(contact, old["ContactTraceSHA256"])
        report.update(OriginalFailedRun=rel(reuse.parent), OriginalHead=old["Head"],
                      OriginalReportSHA256=sha, ChangedSinceOriginal=touched,
                      ReusedCore=rel(log), CoreLogSHA256=digest(log))
    return report, sequence


def launch(folder, name, args):
    print("运行", name, file=sys.stderr, flush=True)
    with (folder / (name + ".txt")).open("xb") as log:
        proc = subprocess.run(args, cwd=ROOT, env=dict(os.environ, DOTNET_CLI_UI_LANGUAGE="en-US"),
                              stdout=log, stderr=subprocess.STDOUT)
    return proc.returncode


def archive(folder, name, target, started, required=True):
    path = unlinked(LOCAL, name)
    dest = folder / target
    if not path.is_file() or path.stat().st_mtime_ns < started or not path.stat().st_size:
        require(not required, f"缺少本轮产生的文件 {path}")
        return
    dest.parent.mkdir(parents=True, exist_ok=True)
    require(not dest.exists(), f"重复的归档目标 {dest}")
    shutil.copyfile(path, dest)


def capture_core(folder, report, reuse):
    if reuse:
        check_hash(reuse, report["OriginalReportSHA256"])
        failed_source(reuse, report, live=True)
        for name in ("Core.txt", "Core.trace", "core-tests.trx", "PacksCore.trace", "ContactCore.trace"):
            shutil.copyfile(reuse.parent / name, folder / name)
    else:
        started = time.time_ns()
        status = launch(folder, "Core", [*POWERSHELL, "-File", "tools/check.ps1"])
        archive(folder, "TestResults/core-tests.trx", "core-tests.trx", started, not status)
        archive(folder, "moonhook-core.trace", "Core.trace", started, not status)
        archive(folder, "packs-core.trace", "PacksCore.trace", started, not status)
        archive(folder, "contact-core.trace", "ContactCore.trace", started, not status)
        require(not status, f"Core 失败，退出码 {status}")
    report["Core"] = core_output(folder / "Core.txt")
    require(len(tests(folder / "core-tests.trx")) == report["Core"]["Tests"], "TRX 与 Core 数量不符")
    sha = digest(folder / "Core.trace")
    require("Moonhook .NET trace SHA256 " + sha in read(folder / "Core.txt"), "Core trace 未绑定")
    report["TraceSHA256"]["Core"] = sha
    report["PackTraceSHA256"] = digest(folder / "PacksCore.trace")
    require("Unit packs .NET trace SHA256 " + report["PackTraceSHA256"] in read(folder / "Core.txt"),
            "Core 日志没有绑定内容包轨迹")
    report["ContactTraceSHA256"] = digest(folder / "ContactCore.trace")
    require(("Contact .NET trace SHA256 " + report["ContactTraceSHA256"]) in read(folder / "Core.txt").splitlines(),
            "Core 日志没有绑定接敌轨迹")


def capture_unity(folder, name, report):
    options = TASKS[name]
    started = time.time_ns()
    status = launch(folder, name, [*POWERSHELL, "-File", "tools/unity.ps1", *options])
    archive(folder, options[0] + ".log", name + ".log", started, not status)
    if name == "Test":
        archive(folder, "EditMode.xml", "EditMode.xml", started, not status)
    if options[0] == "Studio":
        archive(folder, "moonhook-unity.trace", name + ".trace", started, not status)
        archive(folder, "contact-unity.trace", "Contact" + name + ".trace", started, not status)
    if name == "Headless":
        archive(folder, "packs-unity.trace", "PacksPlayer.trace", started, not status)
    if name in ("Preview", "Studio", "English", "zh960", "en1440") and (folder / (name + ".log")).exists():
        lines = read(folder / (name + ".log")).splitlines()
        if not status or any(s.startswith("HXLS_PREVIEW ") for s in lines):
            images = previews(lines)
            for image in images:
                archive(folder, image, name + "/" + image, started, not status)
            report[name + "Screens"] = len(images)
    require(not status, f"{name} 失败，退出码 {status}")
    if name == "Test":
        report["EditMode"] = len(tests(folder / "EditMode.xml"))
    if name == "Build":
        report["BuildHashes"] = build_hashes(ROOT, report["Head"])
    if options[0] == "Studio":
        contact_replay(name, read(folder / (name + ".log")).splitlines(),
                       folder / "ContactCore.trace", folder / ("Contact" + name + ".trace"))
        path = folder / (name + ".trace")
        report["TraceSHA256"][name] = digest(path)
        if report["TraceSHA256"][name] != report["TraceSHA256"]["Core"]:
            same_rows(name, read(folder / "Core.trace").splitlines(), read(path).splitlines())
            require(False, f"{name} 回放字节差异")


def hashes(folder):
    return {p.relative_to(folder).as_posix(): digest(p) for p in sorted(folder.rglob("*"))
            if p.is_file() and p.name != "report.json"}


def execute(report, sequence, reuse=None):
    folder = directory("executions")
    print("原始记录", folder, file=sys.stderr, flush=True)
    start = time.monotonic()
    report["StepSeconds"] = {}
    report["StartedUtc"] = datetime.now(timezone.utc).isoformat()
    stage = "Inspect"
    step_start = None
    try:
        with unity_lock() if "Test" in sequence or "Core" in sequence else nullcontext():
            for stage in sequence:
                step_start = time.monotonic()
                assert_state(report)
                if stage == "Inspect":
                    paths = report["Plan"]["touched"]
                    if any(docs_only(p) for p in paths):
                        require(not launch(folder, "Docs", [*POWERSHELL, "-File", "tools/check-docs.ps1"]),
                                "文档结构检查失败")
                    if any(p.startswith("tools/acceptance/") for p in paths):
                        require(not launch(folder, "Tools", [sys.executable, "-B", "-m", "unittest",
                                                            "discover", "-s", "tools/acceptance"]), "工具自测失败")
                    for key in ("Docs", "Tools"):
                        check = folder / (key + ".txt")
                        if check.is_file():
                            inspection_summary(key, check)
                elif stage in ("Core", "ReusedCore"):
                    capture_core(folder, report, reuse)
                else:
                    if stage == "Test":
                        idle()
                    capture_unity(folder, stage, report)
                report["Steps"].append(stage)
                report["StepSeconds"][stage] = round(time.monotonic() - step_start, 3)
            stage = "Checks"
            step_start = time.monotonic()
            report["Artifacts"] = hashes(folder)
            if "Studio" in sequence:
                inspect_views({}, folder, report)
            report["StepSeconds"][stage] = round(time.monotonic() - step_start, 3)
        report.update(Result="PASS", ExitCode=0)
    except Exception as exc:
        if step_start is not None and stage not in report["StepSeconds"]:
            report["StepSeconds"][stage] = round(time.monotonic() - step_start, 3)
        report.update(FailedAt=stage, Error=f"{stage} {exc}")
    finally:
        try:
            assert_state(report)
            report["CleanAfter"] = True
        except Exception as exc:
            report.update(Result="FAIL", ExitCode=1, Error=f"{report['Error'] or ''} 收尾异常 {exc}")
        report["DurationSeconds"] = round(time.monotonic() - start, 3)
        if "Artifacts" not in report:
            report["Artifacts"] = hashes(folder)
        path = folder / "report.json"
        path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return path
