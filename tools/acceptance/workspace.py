"""Repository and Unity asset checks performed before live execution."""
from pathlib import Path
import re

from common import ROOT, digest, git, load, read, require

BUILD_FILES = ["HxlsNext.exe", "HxlsNext_Data/sharedassets0.assets", "HxlsNext_Data/resources.assets",
               *(f"HxlsNext_Data/Managed/Hxls.{name}.dll" for name in ("Player", "Content", "Simulation"))]
PACKAGES = {"com.hxls.base": "content/base", "com.hxls.core": "src/Core", "com.hxls.examples": "examples"}


def unlinked(root, name):
    path = root / name
    require(path.resolve() == path, f"工程路径不可重定向 {path}")
    return path


def build_hashes(root):
    return {p: digest(unlinked(root / "builds/Windows", p)) for p in BUILD_FILES}


def check_build(report):
    expected = {p.replace("\\", "/"): v for p, v in report.get("BuildHashes", {}).items()}
    require(set(expected) == set(BUILD_FILES), "缺少完整构建指纹，不能确认本机玩家")
    current = build_hashes(ROOT)
    changed = [p for p in current if expected[p] != current[p]]
    require(not changed, f"本机构建与报告不符 {changed}")
    return current


def assets(root):
    paths = set(git("ls-files", "-z", root=root).split("\0"))
    for name in ("local", "local/TestResults", "builds/Windows", "unity/Library", "unity/Temp", "unity/Obj",
                 "unity/Packages", "unity/Assets", "tools", "content", "src", *PACKAGES.values()):
        unlinked(root, name)
    for project in [Path(p) for p in paths if p.endswith(".csproj")]:
        for name in ("obj", "bin"):
            unlinked(root, project.parent / name)
    deps = load(root / "unity/Packages/manifest.json")["dependencies"]
    for name, folder in PACKAGES.items():
        require(deps[name] == "file:../../" + folder and folder + "/package.json" in paths,
                f"本地包路径错误 {name}")
    for assembly in ("Content", "Simulation"):
        definition = load(root / f"src/Core/{assembly}/Hxls.{assembly}.asmdef")
        require(definition["noEngineReferences"] is True, f"核心程序集引用引擎 {assembly}")
    roots = {"unity/Assets", *PACKAGES.values()}
    guids, expected = {}, set()
    for path in sorted(paths):
        if not any(path.startswith(folder + "/") for folder in roots):
            continue
        if path.endswith(".meta"):
            ids = re.findall(r"^guid: ([0-9a-f]{32})\s*$", read(unlinked(root, path)), re.MULTILINE)
            require(len(ids) == 1, f"GUID 缺失或不唯一 {path}")
            require(ids[0] not in guids, f"GUID 重复 {path} {guids.get(ids[0])}")
            guids[ids[0]] = path
        else:
            while path not in roots:
                expected.add(path + ".meta")
                path = path.rsplit("/", 1)[0]
    diff = expected ^ set(guids.values())
    require(not diff, f"Unity 资源未配对 {sorted(diff)}")
    return guids


def assert_state(report):
    status = git("status", "--porcelain=v1", "-uall")
    require(not status, f"工作树有修改，保留现场 {status}")
    require(git("rev-parse", "HEAD") == report["Head"] and git("branch", "--show-current") == report["Branch"]
            and git("rev-parse", "refs/heads/main") == report["Main"], "运行期间 HEAD、分支或 main 改变")


def preflight(report, roots):
    require(Path.cwd().resolve() == ROOT and roots.get(report["Branch"]) == (ROOT, report["Head"]),
            "必须在登记的当前工作树根运行，核实分支与完整 HEAD")
    assert_state(report)
    git("diff", "--check", report["Base"], report["Head"], "--")
    return len(assets(ROOT))
