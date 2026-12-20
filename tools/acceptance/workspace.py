"""Repository and Unity asset checks performed before live execution."""
from pathlib import Path
import re

from common import ROOT, digest, git, load, read, require

RUNTIME = load(Path(__file__).with_name("runtime.json"))
REQUIRED = {"Hxls.Player", "Hxls.Content", "Hxls.Simulation"}
DEPENDENCIES = {
    "Hxls.Content": set(),
    "Hxls.Simulation": {"Hxls.Content"},
    "Hxls.Storage": {"Hxls.Content"},
    "Hxls.SharedUI": {"Hxls.Content"},
    "Hxls.Studio": {"Hxls.Content", "Hxls.Storage", "Hxls.SharedUI", "Unity.InputSystem"},
    "Hxls.BattleView": {"Hxls.Content", "Hxls.Simulation", "Hxls.SharedUI"},
    "Hxls.Player": (RUNTIME.keys() - {"Hxls.Player"}) | {"Unity.InputSystem"},
}
MANAGED = "HxlsNext_Data/Managed/"
PACKAGES = {"com.hxls.base": "content/base", "com.hxls.core": "src/Core", "com.hxls.examples": "examples"}


def unlinked(root, name):
    path = root / name
    require(path.resolve() == path, f"工程路径不可重定向 {path}")
    return path


def assemblies(paths):
    """Only allow reviewed runtime assemblies, including in intermediate and historical revisions."""
    require(RUNTIME.keys() == DEPENDENCIES.keys(), "程序集清单与依赖规则不同步")
    definitions = {p for p in paths if p.endswith(".asmdef") and
                   p.startswith(("src/Core/", "src/Host/", "unity/Assets/_Project/Runtime/"))}
    unknown = definitions.difference(RUNTIME.values())
    require(not unknown, f"未登记的运行时程序集 {sorted(unknown)}")
    names = {name for name, path in RUNTIME.items() if path in definitions}
    require(REQUIRED <= names, f"缺少运行时程序集 {sorted(REQUIRED - names)}")
    return names


def check_dependencies(root, names):
    for name in sorted(names):
        definition = load(unlinked(root, RUNTIME[name]))
        require(definition["name"] == name, f"程序集名与清单不符 {name}")
        if name in ("Hxls.Content", "Hxls.Simulation", "Hxls.Storage"):
            require(definition.get("noEngineReferences") is True, f"无引擎程序集引用引擎 {name}")
        refs = set(definition.get("references", []))
        invalid = refs - (DEPENDENCIES[name] & (names | {"Unity.InputSystem"}))
        require(not invalid, f"{name} 引用方向错误或依赖缺失 {sorted(invalid)}")


def build_files(head):
    # A previous report must be judged by its own product sources, never by today's output folder.
    paths = git("ls-tree", "-r", "--name-only", "-z", head, "--", "src/Core", "src/Host",
                "unity/Assets/_Project/Runtime").split("\0")
    return ["HxlsNext.exe", "HxlsNext_Data/sharedassets0.assets", "HxlsNext_Data/resources.assets",
            *(f"{MANAGED}{name}.dll" for name in sorted(assemblies(paths)))]


def build_hashes(root, head):
    player = root / "builds/Windows"
    expected = build_files(head)
    actual = {MANAGED + file.name for file in unlinked(player, MANAGED).iterdir()
              if file.name.lower().startswith("hxls.") and file.suffix.lower() == ".dll"}
    diff = actual ^ {p for p in expected if p.startswith(MANAGED)}
    require(not diff, f"构建与程序集清单不符 {sorted(diff)}")
    return {p: digest(unlinked(player, p)) for p in expected}


def fingerprints(report):
    supplied = report.get("BuildHashes", {})
    expected = {p.replace("\\", "/"): v for p, v in supplied.items()}
    require(len(supplied) == len(expected) and set(expected) == set(build_files(report["Head"]))
            and all(re.fullmatch(r"[a-fA-F0-9]{64}", v) for v in expected.values()),
            "缺少完整构建指纹，不能确认本机玩家")
    return expected


def check_build(report):
    expected = fingerprints(report)
    current = build_hashes(ROOT, report["Head"])
    changed = [p for p in current if expected[p] != current[p]]
    require(not changed, f"本机构建与报告不符 {changed}")
    return current


def assets(root, touched=()):
    paths = set(git("ls-files", "-z", root=root).split("\0"))
    names = assemblies(paths)
    removed = set(touched).intersection(RUNTIME.values()) - paths
    require(not removed, f"运行时程序集移除须单独调整验收清单 {sorted(removed)}")
    check_dependencies(root, names)
    packages = PACKAGES.copy()
    if "Hxls.Storage" in names:
        packages["com.hxls.host"] = "src/Host"
    for name in ("local", "local/TestResults", "builds/Windows", "unity/Library", "unity/Temp", "unity/Obj",
                 "unity/Packages", "unity/Assets", "tools", "content", "src", *packages.values()):
        unlinked(root, name)
    for project in [Path(p) for p in paths if p.endswith(".csproj")]:
        for name in ("obj", "bin"):
            unlinked(root, project.parent / name)
    deps = load(root / "unity/Packages/manifest.json")["dependencies"]
    locked = load(root / "unity/Packages/packages-lock.json")["dependencies"]
    for entries in (deps, locked):
        require({k for k in entries if k.startswith("com.hxls.")} == packages.keys(), "本地包清单与程序集不符")
    for name, folder in packages.items():
        source = folder + "/package.json"
        require(deps[name] == "file:../../" + folder and source in paths, f"本地包路径错误 {name}")
        info = load(unlinked(root, source))
        require(info["name"] == name and locked[name]["version"] == deps[name]
                and locked[name]["source"] == "local"
                and locked[name]["dependencies"] == info.get("dependencies", {}), f"本地包锁定不符 {name}")
    roots = {"unity/Assets", *packages.values()}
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
    return len(assets(ROOT, report["Plan"]["touched"]))
