"""Risk-based manual work and read-only worker intake. No implicit dispatch or approval."""
from concurrent.futures import ThreadPoolExecutor
from itertools import combinations
from pathlib import Path
import re

from common import ROOT, changes, check_hash, digest, docs_only, git, local, read, require, revision
from results import tests
from workspace import assets

TIERS = ("light", "standard", "full")
LEVELS = ("Inspect", "Core", "Unity", "Player", "Studio")
MOBILE = "unity/Assets/Settings/Mobile_RPAsset.asset"
DUTIES = {
    "G": "锁定基线和允许范围。审阅候选、串行合流，独占 Unity、构建目录与桌面。核对差异、实操和缺口后独立签收。",
    "V": "基线锁定后先核实旧证据与预期。每份候选到达即可查父链、范围和原件。实测版产生后比对原始结果和首差，提交核对摘要。",
    "K": "接口冻结后按影响清单查旧约定，准备指南与知识条目的差异草稿。待实测结果到齐后补适用版本、失败与未测项。",
}
MANUAL = {
    "light": "按影响补相关操作。未改变玩家行为可说明理由后免普通窗口。保留失败现场。",
    "standard": "普通窗口走一条完整主流程，覆盖返回和关键反例。通常选 8–15 张关键图。已由自动化证实的独立分支不逐个重演。",
    "full": "从真实入口完成整段旅程和异常恢复。核对语言、尺寸、输入来源及关键画面。发行另验隔离解压和异机范围。",
}


def classify(paths, tier="auto", release=False):
    """Select the minimum machine chain independently of the size of the manual pass."""
    product = [p for p in paths if not docs_only(p)
               and (not p.startswith("tools/acceptance/") or p == "tools/acceptance/runtime.json")]
    shared = any(p.startswith(("src/Core/", "src/Host/", "content/", "examples/", "schemas/")) for p in product)
    visible = any(p.startswith(("unity/Assets/", "src/Host/", "content/", "examples/"))
                  and "/Tests/" not in p and "/Editor/" not in p for p in product)
    build = any(p.startswith(("unity/ProjectSettings/", "unity/Packages/", "unity/Assets/_Project/Editor/"))
                or p in ("tools/unity.ps1", "tools/package.ps1", "tools/acceptance/runtime.json") for p in product)
    editor = any(p.startswith("unity/") for p in product)
    unknown = [p for p in product if not p.startswith(("unity/", "src/Core/", "src/Host/", "content/", "examples/",
               "schemas/", "tests/", "dotnet/", "tools/Sim/", "tools/Calibration/")) and p not in (
                   "tools/check.ps1", "tools/check-docs.ps1", "tools/package.ps1", "tools/unity.ps1",
                   "tools/acceptance/runtime.json", "HxlsNext.sln", "global.json", "NuGet.config")]
    runtime = [p.removesuffix(".meta") for p in product if p.startswith("unity/Assets/_Project/Runtime/")]
    crossover = any("/SharedUI/" in p for p in runtime) or (
        any("/Studio/" in p for p in runtime) and any(
            "/Studio/" not in p and not p.endswith("Smoke.cs") for p in runtime))
    simulation = any(p.startswith("src/Core/Simulation/") and p.endswith(".cs") for p in paths)
    required = "full" if release or crossover else "standard" if visible or build or simulation or unknown else "light"
    requested = required if tier == "auto" else tier
    chosen = TIERS[max(TIERS.index(requested), TIERS.index(required))]
    level = ("Studio" if chosen == "full" or visible or unknown else "Player" if chosen == "standard"
             else "Unity" if shared or editor else "Core" if product else "Inspect")
    notes = []
    if simulation:
        notes.append("模拟逻辑变化，核对玩家可见结果与旧回放")
    if crossover:
        notes.append("工坊与玩家运行时同时改变，连走创作、试玩、返回及异常恢复")
    if requested != chosen:
        notes.append(f"{requested} 低于变更要求，采用 {chosen}")
    if unknown:
        notes.append("未分类路径保守升级，需复核 " + "、".join(unknown))
    if "docs/play.txt" in paths:
        notes.append("说明随包分发，旧 ZIP 不能证明新说明已入包")
    if any(docs_only(p) for p in paths):
        notes.append("运行文档自检并核对所改事实")
    if any(p.startswith("tools/acceptance/") for p in paths):
        notes.append("另跑工具自测及封存证据回放")
    if any(p.startswith("tools/Calibration/") for p in paths):
        notes.append("另按 docs/scale-calibration.md 复算独立校准工具，核对输入版本和限制")
    if release:
        notes.append("发行需另行授权、检查样例清单和解压目录，脚本不会打包或发布")
    return {"tier": chosen, "requiredTier": required, "level": level, "manual": MANUAL[chosen], "notes": notes,
            "narrow": level == "Studio", "extraViews": chosen == "full", "release": release}


def documentation(paths):
    """Only suggest destinations. K never modifies the controller's files."""
    targets = {"docs/roadmap.md": "核实已完成与仍未验证的范围"}
    if any(p.startswith(("src/Core/", "src/Host/", "unity/", "examples/", "content/")) for p in paths):
        targets.update({"docs/architecture.md": "实现与兼容边界", "docs/knowledge/cards.md": "有跨阶段价值的判断"})
    if any(p.startswith(("schemas/", "src/Core/Content/", "examples/")) for p in paths):
        targets["docs/specs/content.md"] = "读写、版本、旧图与拒绝条件"
    if any(p.startswith("src/Host/") for p in paths):
        targets.update({"docs/specs/content.md": "草稿读写与保存冲突", "docs/specs/unit-packs.md": "提供者与启动快照"})
    if any(p.startswith(("src/Core/Simulation/", "unity/Assets/_Project/Runtime/")) for p in paths):
        targets["docs/specs/battle.md"] = "操作、时钟、实例与回放"
    if any(p.startswith(("unity/Assets/", "tools/package", "examples/")) for p in paths):
        targets.update({"README.md": "入口和最短操作", "docs/creator-guide.md": "实际可用路径",
                        "docs/play.txt": "随包操作和样例"})
    if any(p.startswith("tools/acceptance/") for p in paths):
        targets["docs/specs/acceptance.md"] = "分工、分级与工具命令"
    if any(p.startswith(("tools/", "tests/", "unity/", "src/Host/")) for p in paths):
        targets.update({"docs/specs/verification.md": "验证层次和证据", "docs/pitfalls/README.md": "复现与回归入口"})
    return [{"path": p, "reason": why, "changed": p in paths} for p, why in targets.items()]


def plan(base, head, tier="auto", release=False):
    paths = changes(base, head)
    return {"base": base, "head": head, "touched": paths, "docs": documentation(paths),
            **classify(paths, tier, release)}


def registered():
    entries = {}
    for block in git("worktree", "list", "--porcelain", "-z").split("\0\0"):
        fields = dict(x.split(" ", 1) for x in block.split("\0") if " " in x)
        if "branch" in fields:
            entries[fields["branch"].removeprefix("refs/heads/")] = (
                Path(fields["worktree"]).resolve(), fields["HEAD"])
    return entries


def in_scope(path, allowed):
    return any(path.startswith(rule) if rule.endswith("/") else path == rule for rule in allowed)


def past_attempts(item, tree):
    history = []
    for value in item.get("attempts", []):
        path = local(value, tree / "local")
        require(path != local(item["test"], tree / "local"), "不能重复计入最终轮次")
        entry = {"path": value}
        if path.is_file():
            entry["sha256"] = digest(path)
            try:
                entry["count"] = len(tests(path))
                entry["state"] = "passed"
            except (ValueError, SyntaxError) as exc:
                entry.update(state="failed-or-invalid", error=str(exc))
        else:
            entry["state"] = "no-result"
        history.append(entry)
    return history


def inspect_worker(item, *, roots, base, approval):
    branch, head = item["branch"], revision(item["head"])
    require(branch in roots, f"分支未登记 {branch}")
    tree, tip = roots[branch]
    require(tree != ROOT and tip == head and git("branch", "--show-current", root=tree) == branch,
            f"角色工作树不符或分支已前进 {branch}")
    require(Path(git("rev-parse", "--show-toplevel", root=tree)).resolve() == tree, "角色根目录不符")
    require(git("show", "-s", "--format=%P", head) == base, "不是指定基线的唯一直接子提交")
    if approval:
        require(read(local(approval, tree / "local")).strip() == base, "角色核准 SHA 不符")
    paths = changes(base, head)
    allowed = item["allow"]
    require(isinstance(allowed, list) and allowed and paths, "角色范围或提交为空")
    outside = [p for p in paths if not in_scope(p, allowed)]
    require(not outside, f"越界路径 {outside}")
    git("diff", "--check", base, head, "--")
    merge = item.get("merge")
    if merge:
        parents = git("show", "-s", "--format=%P", revision(merge)).split()
        require(len(parents) == 2 and parents[1] == head, "合并提交第二父不符")
    status = git("status", "--porcelain=v1", "-uall", root=tree).splitlines()
    review = []
    if status:
        require(status == [" M " + MOBILE], f"工作树有未核对修改 {status}")
        review.append(f"工作区不干净，单独复核未暂存 {MOBILE}，摘要 {digest(tree / MOBILE)}")
    if git("show", "-s", "--format=%ae %ce", head) != git("show", "-s", "--format=%ae %ce", base):
        review.append("作者或提交者与核准基线不同")
    doc = local(item["report"], tree / "local")
    body = read(doc)
    require(head in body and base in body, "交付报告缺少候选或父 SHA")
    result = local(item["test"], tree / "local")
    require(result.parent.name in body, "报告未引用该轮原始结果")
    fingerprint = check_hash(result, item["sha256"]) if item.get("sha256") else digest(result)
    if not item.get("sha256"):
        review.append("未提供原始结果摘要，输出仅记录本次所见值")
    names = tests(result)
    require(len(names) == item["count"] and item["suite"] and all(
        s.startswith(item["suite"]) for s in names), "定向套件或用例数量不匹配")
    attempts = past_attempts(item, tree)
    guids = assets(tree, paths) if any(s.endswith(".meta") or s.startswith(
        ("unity/Assets/", "unity/Packages/", "src/Core/", "src/Host/", "content/base/", "examples/"))
        for s in paths) else {}
    require(git("rev-parse", "HEAD", root=tree) == head
            and git("status", "--porcelain=v1", "-uall", root=tree).splitlines() == status,
            "核收过程中角色树发生变化")
    return {"id": item["id"], "head": head, "branch": branch, "files": paths, "merge": merge,
            "count": len(names), "test": item["test"], "report": item["report"], "names": names, "sha256": fingerprint,
            "guids": {k: v for k, v in guids.items() if v in paths},
            "reportSHA256": digest(doc), "attempts": attempts, "review": review, "status": status}


def worker_scope(config):
    base = revision(config["base"])
    approval = config.get("approval")
    if approval:
        require(read(local(approval)).strip() == base, "集成树核准 SHA 不符")
    items, roots = config["workers"], registered()
    ids = [w["id"] for w in items]
    require(ids and all(re.fullmatch(r"[A-Za-z0-9_-]+", i) for i in ids)
            and len(ids) == len({i.casefold() for i in ids}),
            "角色编号缺失、无效或重复")
    require(len({x["branch"] for x in items}) == len(items), "候选分支重复")
    return base, approval, items, roots


def task_cards(config):
    """Build copyable prompts from the same scope later used for intake. Never dispatch."""
    base, approval, items, roots = worker_scope(config)
    cards, owners = {}, {}
    for item in items:
        role, branch, allowed = item["id"], item["branch"], item["allow"]
        require(branch in roots, f"{role} 未登记分支 {branch}")
        tree, tip = roots[branch]
        require(tree != ROOT and tip == base and git("branch", "--show-current", root=tree) == branch
                and git("rev-parse", "HEAD", root=tree) == base, f"{role} 工作树或起点不匹配")
        require(not git("status", "--porcelain=v1", "-uall", root=tree), f"{role} 有本地改动，先核实原状态")
        if approval:
            require(read(local(approval, tree / "local")).strip() == base, f"{role} 核准 SHA 不符")
        require(isinstance(allowed, list) and allowed, f"{role} 缺少写入范围")
        for path in allowed:
            require(isinstance(path, str) and not re.search(r'[\\:*?"<>|\x00-\x1f]', path)
                    and all(s and s.casefold() != ".git" and not s.endswith((" ", "."))
                            for s in path.removesuffix("/").split("/")),
                    f"{role} 无效的仓库相对路径 {path}")
            key = path.casefold().rstrip("/") + "/"
            for other, owner in owners.items():
                require(owner == role or not (key.startswith(other) or other.startswith(key)),
                        f"{owner} 与 {role} 写入范围重叠 {path}")
            owners[key] = role
        require(all(isinstance(item.get(k), str) and item[k].strip() for k in ("task", "verify")),
                f"{role} 缺少目标或验证动作")
        lines = [f"## {role} · {branch}", f"工作树 {tree}", f"唯一父提交 {base}",
                 "先核 git status -sb、根目录、登记分支和 HEAD，读本树 AGENTS.md。发现漂移就报告。",
                 config.get("goal"), item["task"], "只写 " + "、".join(allowed) + " 及本树 local/。",
                 item["verify"], "请区分行为约束与本版观测。未约定固定的平衡数值不要扩散到各层。",
                 "保留失败轮与原件。回传一笔本地提交的完整 SHA、报告路径、定向结果路径、"
                 "SHA-256、通过数、套件前缀和未测项。交回总控后停止，不合并、不推送。"]
        cards[role] = "\n\n".join(s for s in lines if s)
    return {"base": base, "cards": cards}


def workers(config, jobs):
    base, approval, items, roots = worker_scope(config)

    def inspect(w):
        try:
            return inspect_worker(w, roots=roots, base=base, approval=approval)
        except (ValueError, KeyError, OSError, TypeError, SyntaxError) as exc:
            return {"id": w["id"], "error": str(exc)}

    if jobs == 1:
        rows = list(map(inspect, items))
    else:
        with ThreadPoolExecutor(max_workers=jobs) as pool:
            rows = list(pool.map(inspect, items))
    conflicts = []
    for a, b in combinations(rows, 2):
        overlap = set(a.get("files", [])) & set(b.get("files", []))
        duplicate = a.get("guids", {}).keys() & b.get("guids", {}).keys()
        if duplicate:
            conflicts.append(f"{a['id']} / {b['id']} GUID 重复 " + "、".join(sorted(duplicate)))
        if overlap:
            conflicts.append(f"{a['id']} / {b['id']} " + "、".join(sorted(overlap)))
    return {"base": base, "candidates": rows, "conflicts": conflicts,
            "errors": [f"{c['id']} {c['error']}" for c in rows if "error" in c] + conflicts,
            "review": [f"{c['id']} {s}" for c in rows for s in c.get("review", [])]}
