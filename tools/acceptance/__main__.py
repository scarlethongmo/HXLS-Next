"""Run from the project root with python -B tools/acceptance --help."""
import argparse
import json
from pathlib import Path
import sys
import time

sys.dont_write_bytecode = True

from capture import execute, prepare
from common import ROOT, digest, git, load, local, rel, require
from evidence import specification
from reporting import write_draft
from review import review_run
from workflow import TIERS, plan, task_cards, workers


def arguments():
    parser = argparse.ArgumentParser(description="HXLS Next 分级验收。除 run --execute 外均为离线核对。")
    sub = parser.add_subparsers(dest="command", required=True)
    for name, description in (("plan", "按提交历史生成分工与文档清单"), ("workers", "并行核收已登记的角色树"),
                              ("run", "检查执行条件。仅 --execute 运行自动链"), ("review", "核对报告、差分与交接草稿")):
        arg = sub.add_parser(name, help=description, description=description)
        if name != "run":
            arg.add_argument("--stdout", action="store_true", help="只输出 JSON，不生成草稿")
        if name != "workers":
            arg.add_argument("--tier", choices=("auto", *TIERS), default="auto")
            arg.add_argument("--release", action="store_true", help="升为发行检查范围。不会打包或发布")
        if name in ("plan", "run"):
            arg.add_argument("--base", required=True)
            arg.add_argument("--head", required=name == "run")
        else:
            arg.add_argument("input", type=Path, help="本树 local/ 下的原始报告或清单")
            arg.add_argument("--jobs", type=int, choices=range(1, 9), default=4)
        if name == "workers":
            arg.add_argument("--cards", action="store_true", help="核对起点并打印短卡，不写文件或派发")
        if name == "run":
            arg.add_argument("--branch", required=True)
            arg.add_argument("--reuse", type=Path, help="失败轮次的 report.json")
            arg.add_argument("--sha256", help="事先记录的失败报告 SHA-256")
            arg.add_argument("--execute", action="store_true", help="在当前干净树执行计划")
        if name == "review":
            arg.add_argument("--before", type=Path)
            arg.add_argument("--attempt", action="append", type=Path, help="需额外列出的较早失败报告，可重复")
            arg.add_argument("--workers", type=Path, help="一并核对本轮已登记的候选清单")
            arg.add_argument("--check-build", action="store_true", help="按实测提交核对本机玩家、资源与全部自研程序集摘要")
            arg.add_argument("--note", action="append", help="附上实际操作、输入来源或缺口，可重复")
            arg.add_argument("--final", help="实测后只有文档变更时指定最终提交")
            arg.add_argument("--window", type=Path, help="窗口目录或已有索引")
            arg.add_argument("--limit", type=int, default=12, help="默认选图数量。关键图与失败图另保留")
    return parser.parse_args()


def cli_path(path):
    return local(path.absolute())


def run_command(args):
    if args.command in ("plan", "run"):
        impact = plan(args.base, args.head or git("rev-parse", "HEAD"), args.tier, args.release)
        if args.command == "plan":
            return {"plan": impact}
        reuse = cli_path(args.reuse) if args.reuse else None
        report, sequence = prepare(impact, args.branch, reuse, args.sha256)
        if not args.execute:
            return {"plan": impact, "sequence": sequence, "dryRun": True, "metas": report["MetaCount"],
                    "reusedCore": report.get("ReusedCore"), "changed": report.get("ChangedSinceOriginal")}
        path = execute(report, sequence, reuse)
        return {"report": path.relative_to(ROOT).as_posix(), "sha256": digest(path), "steps": report["Steps"],
                "stepSeconds": report["StepSeconds"],
                "errors": [report["Error"]] if report["ExitCode"] else []}
    path = cli_path(args.input)
    if args.command == "workers":
        config = load(path)
        return task_cards(config) if args.cards else workers(config, args.jobs)
    spec = specification(path)
    if args.check_build:
        spec["checkBuild"] = True
    if args.note:
        spec.setdefault("notes", []).extend(args.note)
    if args.workers:
        spec["workers"] = rel(cli_path(args.workers))
    if args.attempt:
        spec.setdefault("attempts", []).extend(rel(cli_path(p)) for p in args.attempt)
    if args.final:
        spec["final"] = args.final
    if args.window:
        spec["window"] = rel(cli_path(args.window))
    require(args.limit > 0, "选图数量需为正数")
    before = specification(cli_path(args.before)) if args.before else None
    return review_run(spec, before, args.jobs, args.limit, args.tier, args.release)


def main():
    if not sys.stdout.isatty():
        sys.stdout.reconfigure(encoding="utf-8")
    args = arguments()
    start = time.perf_counter()
    try:
        result = run_command(args)
    except (OSError, ValueError, KeyError, TypeError, AttributeError, IndexError, SyntaxError) as exc:
        result = {"errors": [str(exc)]}
    code = 1 if result.get("errors") else 2 if result.get("review") else 0
    result.update(state=("OK", "FAIL", "REVIEW")[code], command=args.command,
                  seconds=round(time.perf_counter() - start, 3), arguments=sys.argv[1:])
    if args.command == "workers" and args.cards and not args.stdout:
        if code:
            print("\n".join(result["errors"]), file=sys.stderr)
        else:
            print("\n\n".join(result["cards"].values()))
    elif args.command == "run" or args.stdout:
        print(json.dumps(result, indent=2, ensure_ascii=False))
    else:
        folder = write_draft(result)
        print(result["state"], f"{result['seconds']}s", folder / "index.html")
        for reason in result.get("errors", []) + result.get("review", []):
            print(reason)
    return code


if __name__ == "__main__":
    sys.exit(main())
