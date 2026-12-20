"""Single writer for local drafts. No editing old handoffs, sign-off or publication."""
from datetime import datetime, timezone
from html import escape
import json
import os
from urllib.parse import quote
from uuid import uuid4

from common import LOCAL, local
from gallery import embedded
from workflow import DUTIES


def directory(group):
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S-%f")
    key = f"acceptance/{group}/{stamp}-{uuid4().hex[:6]}"
    folder = local(key)
    if folder != LOCAL / key:
        raise ValueError("输出目录不可重定向")
    folder.mkdir(parents=True)
    return folder


def describe(delta):
    if delta.get("basis") == "count":
        return f"总数 {delta['count']:+d}，未逐项比对"
    return f"新增 {len(delta['added'])}，移除 {len(delta['removed'])}"


def sections(result):
    """Use one set of statements for both formats. Keep raw names and event data in JSON."""
    if result.get("errors") or result.get("review"):
        yield "异常与待复核", result.get("errors", []) + result.get("review", [])
    if "candidates" in result:
        yield "候选核对", ["共同父提交 " + result["base"]] + [
            f"{item['id']}　{item['head']}　{len(item['files'])} 个文件，定向通过 {item['count']} 项，"
            f"另存 {len(item['attempts'])} 次尝试。原件 {item['test']}"
            for item in result["candidates"] if "error" not in item]
    run = result.get("current", {})
    if run:
        ids = [f"分支 {run['branch']}，main 记录 {run['main']}", "基线 " + run["base"],
               "实测 " + run["head"], "交付 " + run["final"], " → ".join(run["steps"])]
        if run["postDocs"]:
            ids.append("实测后只改文档 " + "、".join(run["postDocs"]))
        yield "适用范围", ids
        rows = [f"{k}　{v}" for k, v in run["checks"].items()]
        if "net" in run:
            rows.extend([f".NET {run['net']['count']} 项（{run['net']['basis']}），CLI {len(run['cli'])} 组",
                         f"Core 来源 {run['coreHead']}，回放 {run['trace']['lines']} 行"])
        if "packTrace" in run:
            scope = "CLI 与玩家逐行一致" if "Headless" in run.get("views", []) else "CLI"
            rows.append(f"内容包轨迹 {run['packTrace']['lines']} 行，{scope}")
        if "contactTrace" in run:
            matched = [name for name in run.get("views", []) if name in ("Headless", "Studio", "English")]
            scope = "CLI 与 " + "、".join(matched) + " 逐字节一致" if matched else "CLI"
            rows.append(f"接敌轨迹 {run['contactTrace']['lines']} 行，{scope}")
        if "unity" in run:
            rows.append(f"EditMode {len(run['unity'])} 项，逐项核对通过")
        if "localBuild" in run:
            rows.append(f"核对时本机构建与实测报告的 {len(run['localBuild'])} 个文件摘要一致")
        if "screens" in run:
            rows.append("检查场景 " + "、".join(run["views"]))
            rows.append("截图已存 / 日志声明　" + "　".join(
                f"{k} {v['saved']}/{v['logged']}" for k, v in run["screens"].items()))
            rows.extend(f"{k} 各环境一致，{len(v)} 步" for k, v in run["markers"].items())
        if rows:
            yield "V · 原始结果", rows
        rounds = []
        for item in run["history"]:
            rounds.append(f"{item['head'][:12]}　{item['result']}　{item['seconds']} 秒　"
                          + (item["error"] or "记录完成"))
            if item.get("stepSeconds"):
                rounds.append("分段秒数　" + "　".join(f"{k} {v}" for k, v in item["stepSeconds"].items()))
        yield "运行与补验", rounds
        diff = result.get("comparison")
        if diff:
            lines = ["比较对象 " + diff["head"]]
            if "net" in diff:
                net = diff["net"]
                basis = {"display": "方法名与参数", "qualified": "类、方法与参数", "count": "汇总"}[net["basis"]]
                lines.append(".NET " + describe(net) + "（" + basis + "）")
                if net["renames"]:
                    lines.append("原始名单 " + describe(net["raw"]))
                    lines.extend(f"{pair['before']} → {pair['after']}。{pair['reason']}" for pair in net["renames"])
                cli = diff["cli"]
                lines.append(f"CLI {describe(cli)}，变化 {len(cli['changed'])}，新增阵容 " + ("、".join(cli["added"]) or "无"))
                for key, label in (("trace", "Moonhook"), ("packTrace", "双包"), ("contactTrace", "接敌")):
                    if key in diff:
                        lines.append(f"{label} 历史轨迹 " + (str(diff[key]) if diff[key] else "字节一致"))
                if "packInputs" in diff:
                    lines.append("双包提示与确认 " + (str(diff["packInputs"]) if diff["packInputs"] else "逐行一致"))
            if "unity" in diff:
                lines.append("EditMode " + describe(diff["unity"]))
            lines.extend(f"{k}　{'本轮新增' if v == 'added' else v}" for k, v in diff.get("markers", {}).items())
            yield "跨版差异", lines
        frames = result.get("gallery")
        limits = run["notes"] + run["limits"]
        if frames:
            limits = [f"窗口 {frames['window']} 张，混排自动图 {frames['automated']} 张，选看 {len(frames['selected'])} 张",
                      "输入标注　" + "　".join(f"{k} {v}" for k, v in frames["sources"].items())] + limits
        if limits:
            yield "实操记录与未覆盖项", limits
    if "plan" in result:
        p = result["plan"]
        yield "建议验收", [f"{p['base']} → {p['head']}", f"自动链 {p['level']}，实操 {p['tier']}，触及 {len(p['touched'])} 条路径",
                         p["manual"], *p["notes"]]
        yield "K · 文档影响清单", [f"{'已触及' if item['changed'] else '按需核对'}　{item['path']}　{item['reason']}"
                                for item in p["docs"]]
    yield "并行分工", [role + "　" + duty for role, duty in DUTIES.items()]
    yield "G · 待签收", ["核实范围与差异说明，补记普通窗口操作、反例、实际输入来源和未测风险。",
                     "确认交付提交、剩余问题、下一接收人及进入条件。此草稿不改变任务状态。"]


def link(folder, value):
    path, sep, fragment = value.partition("#")
    url = quote(os.path.relpath(local(path), folder).replace("\\", "/"), safe="/.-_")
    return url + (sep + quote(fragment) if sep else "")


def links(result, folder):
    yield "完整 JSON", "result.json"
    run = result.get("current", {})
    for label, key in (("交接原件", "handoff"), ("Core 原始输出", "coreSource")):
        if key in run:
            yield label, link(folder, run[key])
    for key in run.get("checks", {}):
        yield key + " 原件", link(folder, run["report"].rsplit("/", 1)[0] + "/" + key + ".txt")
    for i, row in enumerate(run.get("history", []), 1):
        yield f"第 {i} 轮 {row['result']}", link(folder, row["path"])
    if result.get("comparison"):
        yield "参照报告", link(folder, result["comparison"]["report"])
    if result.get("gallery"):
        yield "全量窗口索引", link(folder, result["gallery"]["index"])
        if result["gallery"]["album"]:
            yield "原始图册", link(folder, result["gallery"]["album"])


def contact_sheet(gallery, folder):
    if not gallery:
        return ""
    inline = embedded(local(gallery["index"]).parent)[1] if gallery["inline"] else {}
    output = ['<section class="wide"><h2>关键图 · 点击查看原件</h2><div class="pictures">']
    for frame in gallery["frames"]:
        key = frame["id"]
        if key not in gallery["selected"]:
            continue
        target = link(folder, frame["target"])
        src = "data:image/jpeg;base64," + inline[key] if inline else target
        title = escape(("失败 · " if frame["failure"] else "") + frame["caption"])
        output.append(f'<a href="{target}"><img loading="lazy" src="{src}" alt="{title}">'
                      f'<small>{escape(frame["source"])}</small>{title}</a>')
    return "".join(output) + "</div></section>"


STYLE = """
*{box-sizing:border-box}body{max-width:1220px;margin:auto;padding:3vw;background:#f2f5f8;color:#152a42;
font:16px/1.65 system-ui,"Microsoft YaHei",sans-serif}header,section{padding:1.35rem 1.65rem;border-radius:12px}
header{background:#122c45;color:white}header a{color:#99e8db;display:inline-block;margin-right:1rem}
h1,h2{margin:.35rem 0 .65rem;line-height:1.35}h1{font-size:1.65rem}h2{font-size:1.1rem;color:#006962}
main,.pictures{display:grid;gap:14px;grid-template-columns:repeat(auto-fit,minmax(min(100%,410px),1fr))}
main{margin-top:14px}section{background:white;border:1px solid #dfe7ed;overflow-wrap:anywhere}
li{margin:.45rem 0}ul{padding-left:1.15rem;margin:0}small{display:block;color:#567287}
.wide{grid-column:1/-1}.pictures{grid-template-columns:repeat(auto-fit,minmax(min(100%,280px),1fr))}
.pictures a{color:#20374c;text-decoration:none}.pictures img{width:100%;border-radius:8px;display:block;margin-bottom:6px}
"""


def role_cards(proposal):
    shared = [f"起点 {proposal['base']}", f"核对到 {proposal['head']}",
              f"自动验证 {proposal['level']}，普通窗口 {proposal['tier']}。{proposal['manual']}",
              "开工条件为总控提供本轮范围和已冻结的提交。按 AGENTS.md 与 docs/specs/acceptance.md 执行。",
              "只读 Git 和指定原件，以消息交回结论。不要改工程、任务状态或原件，不启动 Unity 和普通窗口，不合并或推送。"]
    for role, detail in (
        ("V", ["逐项注明证据对应的 SHA、原件路径、输入与结果。可用 workers 或 review 的 --stdout 模式。",
               "保留失败，说明能否沿用、举出首个分歧及受影响项。找不到的材料列为缺口。"]),
        ("K", ["只列实际受影响的条目。给出文件、章节、依据和可直接纳入的短段落，未验证行为暂不写成完成。",
               *(f"- {s['path']}　{s['reason']}" for s in proposal["docs"])])):
        yield role + "-task.md", "\n\n".join([f"# {role} · 待总控分派", DUTIES[role], *shared, *detail,
                                           "遇到版本漂移或越界就报总控。交回差异后停止。"]) + "\n"


def write_draft(result):
    folder = directory("results")
    title = f"验收核对草稿 · {result['command']} · {result['state']}"
    body = list(sections(result))
    refs = list(links(result, folder))
    if result["command"] == "plan" and "plan" in result:
        for name, card in role_cards(result["plan"]):
            (folder / name).write_text(card, encoding="utf-8")
            refs.append((name[0] + " 任务卡", name))
    md = ["# " + title, "", " · ".join(f"[{label}]({url})" for label, url in refs), ""]
    html = ['<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width">',
            f"<title>{title}</title><style>{STYLE}</style><header>HXLS NEXT　/　仅机器核对 · 待总控签收<h1>{title}</h1>",
            '<a href="handoff.md">交接草稿</a>', *(f'<a href="{url}">{label}</a>' for label, url in refs), "</header><main>"]
    for heading, rows in body:
        md.extend(["## " + heading, "", *("- " + s.replace("\n", " ") for s in rows), ""])
        html.extend([f"<section><h2>{heading}</h2><ul>", *(f"<li>{escape(s)}</li>" for s in rows), "</ul></section>"])
    html.extend([contact_sheet(result.get("gallery"), folder), "</main></html>"])
    (folder / "result.json").write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (folder / "handoff.md").write_text("\n".join(md), encoding="utf-8")
    (folder / "index.html").write_text("\n".join(html), encoding="utf-8")
    return folder
