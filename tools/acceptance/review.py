"""Parallel, read-only V and K tasks. A single caller writes the draft afterwards."""
from concurrent.futures import ThreadPoolExecutor

from common import changes, docs_only, git, load, local, read, require
from evidence import read_run, report_file, source
from gallery import window
from results import case_delta, cli_delta, first_diff
from workflow import LEVELS, TIERS, plan, workers
from workspace import check_build


def compare_names(old, new, renames, review):
    basis = "qualified" if old["qualified"] and new["qualified"] else "display"
    delta = {"count": new["count"] - old["count"], "basis": basis, "renames": []}
    if not old[basis] or not new[basis]:
        require(not renames, "缺少双方名单，不能应用改名说明")
        delta["basis"] = "count"
        if delta["count"] < 0:
            review.append(".NET 汇总数下降，缺少身份对照")
        return delta
    raw = case_delta(old[basis], new[basis])
    delta.update(added=raw["added"][:], removed=raw["removed"][:], raw=raw)
    for pair in renames:
        before, after = pair["before"], pair["after"]
        require(pair["reason"].strip() and before in delta["removed"] and after in delta["added"],
                f"改名说明没有对应的原始差异 {before} → {after}")
        delta["removed"].remove(before)
        delta["added"].remove(after)
        delta["renames"].append(pair)
    if delta["removed"]:
        review.append(".NET 原有用例减少或改名，首项 " + delta["removed"][0])
    return delta


def compare(before, current, renames, review):
    git("merge-base", "--is-ancestor", before["head"], current["head"])
    delta = {"report": before["report"], "head": before["head"]}
    if before["branch"] != current["branch"]:
        review.append("参照来自其他分支，核实是否可比")
    if before["head"] != current["base"]:
        gap = [] if before['base'] == current['base'] else changes(before["head"], current["base"])
        delta["gap"] = gap
        if any(not docs_only(p) for p in gap):
            review.append("参照与本轮基线间有非文档提交，核实遗漏的输入")
    if "net" in current and "net" in before:
        delta["net"] = compare_names(before["net"], current["net"], renames, review)
        delta["cli"] = cli_delta(before["cli"], current["cli"])
        if delta["cli"]["removed"] or delta["cli"]["changed"]:
            review.append("旧 CLI 阵容缺失或结果变化")
        if before["trace"]["sha256"] != current["trace"]["sha256"]:
            a, b = [read(local(row["trace"]["path"])).splitlines() for row in (before, current)]
            delta["trace"] = first_diff(a, b) or {"bytesOnly": True}
            review.append("Moonhook 历史轨迹变化，查看首差")
        else:
            delta["trace"] = None
        if "contactTrace" in before and "contactTrace" in current:
            if before["contactTrace"]["sha256"] != current["contactTrace"]["sha256"]:
                a, b = [read(local(row["contactTrace"]["path"])).splitlines() for row in (before, current)]
                delta["contactTrace"] = first_diff(a, b) or {"bytesOnly": True}
                review.append("接敌历史轨迹变化，查看首差")
            else:
                delta["contactTrace"] = None
    if "unity" in current and "unity" in before:
        delta["unity"] = case_delta(before["unity"], current["unity"])
        if delta["unity"]["removed"]:
            review.append("EditMode 原有用例减少或改名，首项 " + delta["unity"]["removed"][0])
    if "markers" in current and "markers" in before:
        delta["markers"] = {}
        for tag in sorted(before["markers"].keys() | current["markers"].keys()):
            if tag not in before["markers"]:
                delta["markers"][tag] = "added"
            elif diff := first_diff(before["markers"][tag], current["markers"].get(tag, [])):
                delta["markers"][tag] = diff
                review.append(f"{tag} 历史记录从第 {diff['line']} 行起变化")
        missing = [line for line in before["signals"] if line not in current["signals"]]
        if missing:
            delta["missingSignals"] = missing
            review.append("历史通过或工坊配置标记变化")
    return delta


def review_run(spec, before, jobs, limit=12, tier="auto", release=False):
    """The screen inventory, current run, previous run and impact analysis share no output files."""
    raw = load(report_file(spec))
    final = spec.get("final", raw["Head"])
    if raw["Schema"] >= 3:
        recorded = raw["Plan"]
        if tier == "auto" or TIERS.index(tier) < TIERS.index(recorded["tier"]):
            tier = recorded["tier"]
        release = release or recorded["release"]
    with ThreadPoolExecutor(max_workers=jobs) as pool:
        inspection = pool.submit(read_run, spec)
        impact = pool.submit(plan, raw["Base"], final, tier, release)
        gallery = pool.submit(window, spec, raw, limit)
        previous = pool.submit(read_run, before) if before else None
        # The outer pool owns the job budget. Standalone workers can use all slots.
        intake = pool.submit(workers, load(source(spec["workers"])), 1) if "workers" in spec else None
        current = inspection.result()
        proposal = impact.result()
        frames = gallery.result()
        prior = previous.result() if previous else None

    review = []
    if spec.get("checkBuild"):
        current["localBuild"] = check_build(raw)
    require(raw["Head"] == current["head"] and raw["Base"] == current["base"], "报告在核对中改变")
    if LEVELS.index(current["level"]) < LEVELS.index(proposal["level"]):
        review.append("自动链低于按影响推断的级别")
    if proposal["narrow"] and "English" not in current["steps"]:
        review.append("缺少窄屏英文检查")
    if proposal["extraViews"] and len(current.get("views", [])) < 5:
        review.append("缺少两组附加视图")
    if not frames:
        current["limits"].append("未提供普通窗口记录")
    elif not frames["bound"]:
        current["limits"].append("窗口原件无内置版本号，需从交接记录另核对构建")
    if not prior:
        current["limits"].append("未指定上一版，未做跨版比较")
    comparison = compare(prior, current, spec.get("renames", []), review) if prior else None
    result = {"current": current, "plan": proposal, "gallery": frames,
              "comparison": comparison, "review": review, "errors": []}
    if intake:
        batch = intake.result()
        git("merge-base", "--is-ancestor", current["base"], batch["base"])
        for row in batch["candidates"]:
            if "head" in row:
                git("merge-base", "--is-ancestor", row.get("merge") or row["head"], current["head"])
        result.update(candidates=batch["candidates"], base=batch["base"],
                      conflicts=batch["conflicts"], errors=batch["errors"])
        review.extend(batch["review"])
    return result
