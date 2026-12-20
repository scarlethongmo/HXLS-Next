"""Read archived G2 and schema 3 runs. New captures require independent contact traces."""
from pathlib import Path

from common import (ROOT, changes, check_hash, digest, docs_only, git, load, local,
                    read, rel, require, revision, unity_only)
from results import core_output, inspection_summary, tests
from workflow import LEVELS, TIERS
from workspace import fingerprints

CURRENT_SCHEMA = 4


def source(value):
    """Paths inside a manifest are local/-relative. A pin adds a content check."""
    if isinstance(value, dict):
        path = local(value["path"])
        check_hash(path, value["sha256"])
    else:
        path = local(value)
    require(path.is_file(), f"缺少证据 {path}")
    return path


def specification(path):
    data = load(path)
    if "Schema" in data:
        return {"report": rel(path), "sha256": digest(path)}
    require("report" in data, "需要原始 report.json 或含 report 的清单")
    return data


def report_file(spec):
    path = source(spec["report"])
    if "sha256" in spec:
        check_hash(path, spec["sha256"])
    return path


def artifact(folder, name, report):
    path = source(folder / name)
    require(path == folder / name, f"证据不得重定向 {name}")
    if report["Schema"] >= 3:
        require(name in report["Artifacts"], f"归档清单缺少 {name}")
        check_hash(path, report["Artifacts"][name])
    return path


def identity(report):
    require(report["Schema"] in (1, 2, 3, CURRENT_SCHEMA) and Path(report["Tree"]).resolve() == ROOT
            and report["Branch"], "报告版本、工程或分支不符")
    for field in ("Base", "Head", "Main"):
        revision(report[field])
    git("merge-base", "--is-ancestor", report["Base"], report["Head"])
    for field, value in report.get("Expected", {}).items():
        if field in ("Head", "Base", "Tree", "Branch") and value:
            require(report[field] == value, f"原报告未命中预期 {field}")


def same_lineage(earlier, later):
    require(all(earlier[k] == later[k] for k in ("Base", "Branch", "Main", "Tree")),
            "补验的基线、分支、main 或树发生变化")
    return changes(earlier["Head"], later["Head"])


def original_core(path, report):
    """Only a successful Core section with a complete raw trace is reusable."""
    folder = path.parent
    require(report["Steps"][:2] == ["Inspect", "Core"], "缺少独立完成的 Core")
    log = artifact(folder, "Core.txt", report)
    parsed = core_output(log)
    require(parsed == report["Core"], "Core 原件与报告不符")
    trace = artifact(folder, "Core.trace", report)
    sha = check_hash(trace, report["TraceSHA256"]["Core"])
    require(trace.stat().st_size and ("Moonhook .NET trace SHA256 " + sha) in read(log),
            "Core 日志没有绑定对应的回放轨迹")
    if report["Schema"] >= 4 or "Unit packs .NET trace SHA256 " in read(log) or "PackTraceSHA256" in report:
        packs = artifact(folder, "PacksCore.trace", report)
        actual = check_hash(packs, report.get("PackTraceSHA256"))
        require("Unit packs .NET trace SHA256 " + actual in read(log), "内容包轨迹与日志不符")
    if report["Schema"] >= 4 or "ContactTraceSHA256" in report or "Contact .NET trace SHA256 " in read(log):
        contact = artifact(folder, "ContactCore.trace", report)
        actual = check_hash(contact, report.get("ContactTraceSHA256"))
        require(contact.stat().st_size and ("Contact .NET trace SHA256 " + actual) in read(log).splitlines(),
                "接敌轨迹与日志不符")
    if report["Schema"] >= 3:
        trx = artifact(folder, "core-tests.trx", report)
        require(len(tests(trx)) == parsed["Tests"], "Core 测试数与 TRX 不符")
    return log, trace


def failed_source(path, target, *, live=False):
    old = load(path)
    identity(old)
    require(old["Result"] == "FAIL" and old["ExitCode"] == 1 and old["Error"]
            and not old.get("Review"), "只能从已记录失败的运行补验")
    touched = same_lineage(old, target)
    require((touched or old["Head"] == target["Head"]) and (not touched or unity_only(touched)),
            f"变更可能影响 Core，需要重新执行 {touched}")
    require(old["ChecksSHA256"] == target["ChecksSHA256"], "验证器版本改变")
    if live:
        require(old["Schema"] == target["Schema"] and old["Schema"] >= 3
                and TIERS.index(target["Plan"]["tier"]) >= TIERS.index(old["Plan"]["tier"])
                and LEVELS.index(target["Level"]) >= LEVELS.index(old["Level"])
                and (not old["Plan"]["release"] or target["Plan"]["release"]), "补验必须保留原执行范围")
        require(old["ScriptSHA256"] == target["ScriptSHA256"]
                and old["FailedAt"] in ("Test", "Build", "Smoke", "Preview", "Headless", "Studio",
                                        "English", "zh960", "en1440", "Unity")
                and old.get("CleanAfter") is True, "新补验要求当前工具产生、在 Unity 阶段失败且收尾干净的原件")
    log, trace = original_core(path, old)
    return old, touched, log, trace


def core_chain(path, report):
    if "ReusedCore" not in report["Steps"]:
        log, trace = original_core(path, report)
        return path, log, trace
    old_path = source(local(report["OriginalFailedRun"]) / "report.json")
    if report["Schema"] >= 3:
        check_hash(old_path, report["OriginalReportSHA256"])
    old, touched, log, trace = failed_source(old_path, report, live=report["Schema"] >= 3)
    require(old["Head"] == report["OriginalHead"] and old["Core"] == report["Core"]
            and local(report["ReusedCore"]) == log
            and sorted(report["ChangedSinceOriginal"]) == touched, "沿用记录与实际来源或逐提交路径不符")
    sha = check_hash(log, report["CoreLogSHA256"])
    if (path.parent / "Core.txt").exists() or report["Schema"] >= 3:
        check_hash(artifact(path.parent, "Core.txt", report), sha)
    check_hash(artifact(path.parent, "Core.trace", report), digest(trace))
    require(report["TraceSHA256"]["Core"] == digest(trace), "补验与 Core 轨迹摘要不符")
    if report["Schema"] >= 3:
        check_hash(artifact(path.parent, "core-tests.trx", report), digest(log.parent / "core-tests.trx"))
    require(old.get("PackTraceSHA256") == report.get("PackTraceSHA256"), "补验改变了内容包轨迹")
    if "PackTraceSHA256" in old:
        check_hash(artifact(path.parent, "PacksCore.trace", report), old["PackTraceSHA256"])
    require(old.get("ContactTraceSHA256") == report.get("ContactTraceSHA256"), "补验改变了接敌轨迹")
    if "ContactTraceSHA256" in old:
        check_hash(artifact(path.parent, "ContactCore.trace", report), old["ContactTraceSHA256"])
    return old_path, log, trace


def history(spec, path, origin):
    prior = [source(value) for value in spec.get("attempts", [])]
    if origin != path and origin not in prior:
        prior.insert(0, origin)
    require(len(set(prior + [path])) == len(prior) + 1, "补验链包含重复轮次")
    rows = []
    previous = None
    for attempt in prior + [path]:
        item = load(attempt)
        if attempt != path:
            identity(item)
            require(item["Result"] == "FAIL" and item["ExitCode"] == 1 and item["Error"],
                    "先前失败轮次缺少原始失败结果")
            if "ReusedCore" in item["Steps"]:
                core_chain(attempt, item)
        if previous:
            same_lineage(previous, item)
        previous = item
        rows.append({"path": rel(attempt), "sha256": digest(attempt), "head": item["Head"],
                     "result": item["Result"], "error": item.get("Error"),
                     "seconds": item.get("DurationSeconds"), "steps": item["Steps"]})
        if "StepSeconds" in item:
            rows[-1]["stepSeconds"] = item["StepSeconds"]
    return rows


def core_cases(spec, folder, report):
    full, display = [], []
    if report["Schema"] >= 3:
        full = tests(artifact(folder, "core-tests.trx", report))
    elif "trx" in spec:
        full = tests(source(spec["trx"]))
    if "discovered" in spec:
        display = sorted(load(source(spec["discovered"]))["discovered"])
        require(display and all(isinstance(s, str) and s for s in display), "枚举名单无效")
    if full:
        # Discovery outputs method names, whereas TRX also identifies the declaring class.
        names = sorted(s.split(".", 3)[-1] for s in full)
        require(not display or display == names, "TRX 方法名与枚举名单不符")
        display = names
    require(not display or len(display) == report["Core"]["Tests"], "用例名单数量与 Core 不符")
    return {"count": report["Core"]["Tests"], "qualified": full, "display": display,
            "basis": "TRX" if full else "枚举与总数" if display else "仅总数"}


def steps_for(level, narrow, extra, reused):
    index = LEVELS.index(level)
    steps = ["Inspect"]
    if index >= 1:
        steps.append("ReusedCore" if reused else "Core")
    if index >= 2:
        steps.append("Test")
    if index >= 3:
        steps.extend(["Build", "Smoke"])
    if index >= 4:
        steps.extend(["Preview", "Headless", "Studio"])
        if narrow:
            steps.append("English")
        if extra:
            steps.extend(["zh960", "en1440"])
    return steps


def read_run(spec):
    path = report_file(spec)
    d = load(path)
    identity(d)
    require(d["Result"] == "PASS" and d["ExitCode"] == 0 and not d["Error"] and not d["Review"],
            f"运行没有通过 {d.get('Error') or d.get('Review') or d['Result']}")
    level = "Studio" if d["Level"] == "G2 Unity follow-up" else d["Level"]
    require(level in LEVELS, "未知自动验证级别")
    require(d["Schema"] != 2 or "ReusedCore" in d["Steps"], "旧版补验缺少来源")
    require(isinstance(spec.get("notes", []), list) and all(isinstance(s, str) for s in spec.get("notes", [])),
            "notes 应为字符串列表")
    expected = steps_for(level, d.get("Narrow", "English" in d["Steps"]),
                         d.get("ExtraViews", False), "ReusedCore" in d["Steps"])
    require(d["Steps"] in (expected, expected + ["Compare"]), "执行序列与报告不符")
    checks = {}
    if d["Schema"] >= 3:
        require(d["CleanAfter"] and d["Level"] == d["Plan"]["level"]
                and d["Plan"]["head"] == d["Head"] and d["Plan"]["base"] == d["Base"],
                "收尾状态、基线或验证级别不符")
        for key, applies in (("Docs", docs_only), ("Tools", lambda p: p.startswith("tools/acceptance/"))):
            if any(applies(p) for p in d["Plan"]["touched"]) or key + ".txt" in d["Artifacts"]:
                checks[key] = inspection_summary(key, artifact(path.parent, key + ".txt", d))
    final = spec.get("final", d["Head"])
    tail = changes(d["Head"], final) if final != d["Head"] else []
    changed = [p for p in tail if not docs_only(p)]
    require(not changed, f"实测后仍有非文档变更，不能沿用 {changed}")
    data = {"base": d["Base"], "head": d["Head"], "branch": d["Branch"], "main": d["Main"],
            "level": level, "steps": d["Steps"], "report": rel(path), "final": final, "postDocs": tail,
            "checks": checks, "limits": [], "notes": spec.get("notes", [])}
    if "handoff" in spec:
        proof = source(spec["handoff"])
        require(d["Head"] in read(proof), "交接与实测版本不符")
        data["handoff"] = rel(proof)
    origin = path
    if level != "Inspect":
        origin, log, trace = core_chain(path, d)
        data.update(coreSource=rel(log), coreHead=load(origin)["Head"],
                    coreHash=digest(log), cli=d["Core"]["Replays"], net=core_cases(spec, path.parent, d),
                    trace={"path": rel(trace), "sha256": digest(trace), "lines": len(read(trace).splitlines())})
        if "PackTraceSHA256" in d:
            packs = artifact(path.parent, "PacksCore.trace", d)
            data["packTrace"] = dict(path=rel(packs), lines=len(read(packs).splitlines()), sha256=d["PackTraceSHA256"])
        if "ContactTraceSHA256" in d:
            contact = artifact(path.parent, "ContactCore.trace", d)
            data["contactTrace"] = dict(path=rel(contact), lines=len(read(contact).splitlines()),
                                        sha256=d["ContactTraceSHA256"])
        if not data["net"]["qualified"]:
            data["limits"].append("未提供全套 TRX，.NET 只核对" + data["net"]["basis"].removeprefix("仅"))
    if "Test" in expected:
        data["unity"] = tests(artifact(path.parent, "EditMode.xml", d))
        require(len(data["unity"]) == d["EditMode"], "EditMode 原件与报告不符")
        artifact(path.parent, "Test.log", d)
    if "Build" in expected:
        if d["Schema"] >= 4 or "BuildHashes" in d:
            data["build"] = fingerprints(d)
        for name, tag in (("Build", "HXLS_BUILT "), ("Smoke", "HXLS_SMOKE Victory ")):
            require(any(s.startswith(tag) for s in read(artifact(path.parent, name + ".log", d)).splitlines()),
                    f"{name} 构建或冒烟日志缺少完成记录")
    if level == "Studio":
        from traces import inspect_views
        data.update(inspect_views(spec, path.parent, d))
    data["history"] = history(spec, path, origin)
    return data
