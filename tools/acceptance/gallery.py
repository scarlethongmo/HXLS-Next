"""Index local screenshots without copying the originals or inferring the input device."""
import base64
from collections import Counter
import hashlib
from pathlib import Path
import re

from common import check_hash, digest, load, local, read, rel, require
from evidence import report_file, source

IMAGE = (".jpg", ".jpeg", ".png")
AUTOMATED = ("Studio", "Actions", "Preview", "automated")


def embedded(folder):
    html = source(folder / "index.html")
    pairs = re.findall(r'<figure id="(\d+)">[^\n]*?src="data:image/(?:jpeg|png);base64,([^"]+)"', read(html))
    require(pairs and len(pairs) == len(dict(pairs)), "内嵌图缺失或编号重复")
    return html, dict(pairs)


def select(frames, limit, picks):
    """Keep failures and operator bookmarks even if they exceed the suggested size."""
    wanted = set(picks) | {f["id"] for f in frames if f.get("failure") or f.get("key")}
    require(wanted <= {f["id"] for f in frames}, "指定的关键图不存在")
    pool = [f for f in frames if f["source"] not in AUTOMATED] or frames
    if not picks:
        for i in range(min(limit, len(pool))):
            index = round(i * (len(pool) - 1) / max(min(limit, len(pool)) - 1, 1))
            wanted.add(pool[index]["id"])
    return [f["id"] for f in frames if f["id"] in wanted]


def window(spec, report, limit):
    value = spec.get("window")
    if not value:
        return None
    path = source(value) if isinstance(value, dict) else local(value)
    inline, data, bound = {}, {}, False
    head = report['Head']
    if path.is_dir() and (path / "index.json").exists():
        path = source(path / "index.json")
    if path.is_dir():
        folder = path
        raw = [{"id": f.stem, "src": f.name, "caption": f.stem, "source": "未标注"}
               for f in sorted(path.iterdir()) if f.suffix.lower() in IMAGE]
    else:
        folder = path.parent
        data = load(path)
        product = data.get("product", data.get("head"))
        if product:
            require(product == head, "截图索引与实测提交不符")
            bound = True
        if "frames" in data:
            raw = data["frames"]
        elif "screens" in data:
            raw = [dict(meta, id=Path(name).stem, src=name, source="历史窗口")
                   for name, meta in data["screens"].items()]
            require(len(raw) == data["count"], "旧窗口索引总数不符")
        else:
            html, inline = embedded(folder)
            require(data.keys() == inline.keys(), "内嵌图和题注编号不一致")
            raw = [dict(meta, id=key, caption=meta["title"], source="历史窗口") for key, meta in data.items()]
    if "receipt" in spec:
        receipt = load(source(spec["receipt"]))
        require(receipt["built"] == head and receipt["main"] == report["Main"], "收尾记录与版本不符")
        check_hash(report_file(spec), receipt["reportHash"])
        check_hash(source(folder / "index.html"), receipt["galleryHash"])
        if (folder / "build.json").exists():
            require(load(source(folder / "build.json")) == receipt["build"], "窗口构建摘要不符")
        if "BuildHashes" in report:
            require(receipt["build"] == report["BuildHashes"], "自动报告与收尾构建摘要不符")
        bound = True
    if "build" in data and "BuildHashes" in report:
        require(data["build"] == report["BuildHashes"], "窗口与自动报告的构建摘要不符")
    frames = []
    for item in raw:
        key = str(item["id"])
        if inline:
            sha = hashlib.sha256(base64.b64decode(inline[key], validate=True)).hexdigest().upper()
            target = rel(html) + "#" + key
        else:
            image = local(folder / item["src"])
            require(image.suffix.lower() in IMAGE and image.is_file() and image.stat().st_size,
                    f"错误的本地图像 {image}")
            target, sha = rel(image), digest(image)
        require(path.is_dir() or sha == item["sha256"].upper(), f"图片摘要不符 {key}")
        frames.append({"id": key, "caption": item.get("caption", key), "source": item.get("source", "未标注"),
                       "failure": bool(item.get("failure")), "key": bool(item.get("key")),
                       "target": target, "sha256": sha})
    require(frames and len({f["id"] for f in frames}) == len(frames)
            and len({f["target"] for f in frames}) == len(frames), "窗口图片为空或重复")
    count = sum(f["source"] not in AUTOMATED for f in frames)
    require(data.get("window", count) == count and data.get("automated", len(frames) - count) == len(frames) - count,
            "窗口与自动截图统计不符")
    return {"index": rel(path), "album": rel(source(folder / "index.html")) if (folder / "index.html").is_file() else None, "bound": bound, "window": count, "automated": len(frames) - count,
            "sources": dict(Counter(f["source"] for f in frames)), "frames": frames,
            "selected": select(frames, limit, spec.get("picks", [])), "inline": bool(inline)}
