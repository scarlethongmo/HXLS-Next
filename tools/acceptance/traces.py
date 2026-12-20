"""Compare event traces and check the available image inventory for each host."""
from __future__ import annotations

import re
import struct

from common import check_hash, digest, local, read, rel, require
from evidence import artifact, source
from results import first_diff

SIZES = {"Preview": (1080, 675), "Studio": (1440, 900), "English": (960, 600),
         "zh960": (960, 600), "en1440": (1440, 900)}
TUTORIALS = {"HXLS_LESSON": "HXLS_TUTORIAL", "HXLS_AUTHORED": "HXLS_AUTHORED"}


def same_rows(tag, left, right):
    delta = first_diff(left, right)
    if delta:
        require(False, f"{tag} 首差第 {delta['line']} 行，原值 {str(delta['before'])[:300]}，现值 {str(delta['after'])[:300]}")


def contact_replay(name, lines, core, player):
    require(sum(s.startswith("HXLS_CONTACT Passed ") for s in lines) == 1, f"{name} 接敌通过标记缺失或重复")
    if digest(player) != digest(core):
        same_rows("Contact " + name, read(core).splitlines(), read(player).splitlines())
        require(False, f"{name} 接敌轨迹行相同但字节不同")


def pack_inputs(core, player, required=False):
    """Compare the original command and HUD logs, independent of the combat frames."""
    expected, actual = ([line for line in log if line.startswith("HXLS_TRIGGER ")] for log in (core, player))
    if not required and not expected and not actual:
        return  # Historical runs predating input receipts.
    same_rows("Trigger inputs", expected, actual)
    require(len(expected) == 2 and " matched rule=tide " in expected[0]
            and " confirm issue=None current=True rule=tide " in expected[1], "双包提示或确认回执缺失")
    return expected


def png_size(path):
    with path.open("rb") as stream:
        header = stream.read(24)
        require(header[:8] == b"\x89PNG\r\n\x1a\n" and header[12:16] == b"IHDR",
                f"PNG 文件头错误 {path}")
        stream.seek(-12, 2)
        require(stream.read(12) == b"\0\0\0\0IEND\xaeB\x60\x82", f"PNG 尾部缺失 {path}")
    return struct.unpack(">II", header[16:24])


def previews(lines):
    names = [s.removeprefix("HXLS_PREVIEW ") for s in lines if s.startswith("HXLS_PREVIEW ")]
    require(names and len(names) == len(set(names)) and all(re.fullmatch(r"[-\w]+", s) for s in names),
            "截图清单缺失、重复或命名异常")
    return [s + ".png" for s in names]


def pictures(folder, lines, *, name=None, report=None):
    """External Actions archives may retain only a selected, labelled subset."""
    names = previews(lines)
    directory = folder / name if name else folder
    saved = sorted(p.name for p in directory.glob("*.png"))
    require(saved and set(saved) <= set(names), f"存在未声明的图片或没有图片 {directory}")
    if name:
        require(sorted(names) == saved and len(names) == report[name + "Screens"],
                f"{name} 截图数量或名称不符")
    sizes = set()
    for filename in saved:
        path = artifact(folder, name + "/" + filename, report) if name else local(directory / filename)
        sizes.add(png_size(path))
    require(len(sizes) == 1 and (not name or sizes == {SIZES[name]}), f"截图尺寸不符 {directory} {sizes}")
    return {"size": list(sizes.pop()), "saved": len(saved), "logged": len(names), "path": rel(directory)}


def markers(lines, tags):
    data = {}
    for key in tags:
        steps = [s for s in lines if s.startswith(key + " ") and not s.startswith(key + " Passed")]
        require(steps, f"缺少逐步记录 {key}")
        if key in TUTORIALS:
            passed = [s for s in lines if s.startswith(TUTORIALS[key] + " Passed ")]
            require(len(passed) == 1 and " Briefing " in steps[0] and " Completed " in steps[-1],
                    f"{key} 起止或通过标记异常")
        data[key] = steps
    return data


def inspect_views(spec, folder, report):
    logs, screens = {}, {}
    receipts = None
    trace = artifact(folder, "Core.trace", report)
    for name in ("Preview", "Headless", "Studio", "English", "zh960", "en1440"):
        if name not in report["Steps"]:
            continue
        lines = read(artifact(folder, name + ".log", report)).splitlines()
        if name != "Headless":
            screens[name] = pictures(folder, lines, name=name, report=report)
        if name == "Preview":
            continue
        if name in ("Headless", "Studio", "English"):
            require("HXLS_STUDIO Passed" in lines and any(s.startswith("HXLS_MOONHOOK Passed ") for s in lines),
                    f"{name} 缺少 Studio 或 Moonhook 通过记录")
            player = artifact(folder, name + ".trace", report)
            if digest(trace) != digest(player):
                same_rows(name, read(trace).splitlines(), read(player).splitlines())
                require(False, f"{name} 轨迹行相同但字节不同")
            check_hash(player, report["TraceSHA256"][name])
            if report["Schema"] >= 4 or "ContactTraceSHA256" in report:
                contact = artifact(folder, "ContactCore.trace", report)
                check_hash(contact, report.get("ContactTraceSHA256"))
                contact_replay(name, lines, contact, artifact(folder, "Contact" + name + ".trace", report))
            if name == "Headless" and (report["Schema"] >= 4 or "PackTraceSHA256" in report):
                require(any(s.startswith("HXLS_PACKS Passed ") for s in lines), "缺少内容包玩家回放")
                receipts = pack_inputs(read(artifact(folder, "Core.txt", report)).splitlines(), lines,
                                       required=report["Schema"] >= 4)
                core = artifact(folder, "PacksCore.trace", report)
                player = artifact(folder, "PacksPlayer.trace", report)
                check_hash(core, report["PackTraceSHA256"])
                if digest(player) != digest(core):
                    same_rows("Packs", read(core).splitlines(), read(player).splitlines())
                    require(False, "内容包轨迹行相同但字节不同")
        logs[name] = lines
    for value in spec.get("actions", []):
        path = source(value)
        name = path.parent.name
        require(name not in logs and name not in screens, f"重复的 Actions 标签 {name}")
        logs[name] = read(path).splitlines()
        screens[name] = pictures(path.parent, logs[name])
    expected = {key: read(source(value)).splitlines() for key, value in spec.get("markers", {}).items()}
    keys = set(expected)
    for lines in logs.values():
        for key, summary in TUTORIALS.items():
            if any(s.startswith((key + " ", summary + " ")) for s in lines):
                keys.add(key)
    if report["Schema"] >= 3:
        keys.update(TUTORIALS)
    tags = sorted(keys)
    reference = markers(logs["Headless"], tags)
    for tag in expected:
        same_rows("参照 " + tag, expected[tag], reference[tag])
    summaries = ("HXLS_ACTIONS ", "HXLS_AUTHORED Passed", "HXLS_TUTORIAL ", "HXLS_AUTHOR_EDIT ")
    control = [s for s in logs["Headless"] if s.startswith(summaries)]
    require(any(s.startswith("HXLS_ACTIONS Passed ") for s in control), "缺少 Actions 通过记录")
    if "HXLS_AUTHORED" in keys:
        require(any(s.startswith("HXLS_AUTHOR_EDIT ") for s in control), "缺少工坊配置记录")
    for name, lines in logs.items():
        current = markers(lines, tags)
        for tag in tags:
            same_rows(name + " " + tag, reference[tag], current[tag])
        same_rows(name, control, [s for s in lines if s.startswith(summaries)])
    return {"screens": screens, "markers": reference, "signals": control, "views": list(logs),
            "packInputs": receipts}
