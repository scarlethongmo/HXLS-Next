"""Convert an HXLS v1 or v2 author file into a unit pack of the same format."""

import argparse
import hashlib
import json
from pathlib import Path
import re
import stat
import sys
import tempfile


LIMIT = 65536
FILES = ("pack.json", "pack.sha256")
UNITS = {
    "ticksPerSecond": 30, "distancePerTile": 100, "normalSpeed": 100,
    "speed": "relativeToTravelTicks", "interval": "startToStart",
}


def require(ok, path, message):
    if not ok:
        raise ValueError(f"{path}: {message}")


def record(value, path, fields):
    require(type(value) is dict, path, "expected object")
    fields = fields.split()
    for key in fields:
        require(key in value, f"{path}.{key}", "required")
    for key in value:
        require(key in fields, f"{path}.{key}", "unknown field")


def integer(value, path, low, high):
    require(type(value) is int and low <= value <= high, path, f"expected integer {low}..{high}")


def key(value, path):
    require(type(value) is str and re.fullmatch(r"[a-z][a-z0-9_-]{0,23}", value),
            path, "expected an ASCII key matching [a-z][a-z0-9_-]{0,23}")
    return value


def package(value, path):
    key(value, path)
    require(value not in ("base", "local", "examples"), path, "reserved package id")


def name(value, path):
    require(type(value) is str and 1 <= len(value) <= 32 and not value.isspace()
            and not re.search(r"[\x00-\x1f\x7f-\x9f\ud800-\udfff]", value),
            path, "expected 1..32 Unicode scalars, no controls or blank names")


def stats(data, path, role):
    # UnitStats uses integer map units and start-to-start ticks, including windup.
    record(data, path, "health power range radius speed interval windup air")
    integer(data["health"], path + ".health", 1, 1_000_000)
    integer(data["power"], path + ".power", int(role in ("tower", "duelist")),
            0 if role == "trap" else 1_000_000)
    attacks = data["power"] > 0
    integer(data["range"], path + ".range", int(role == "tower"),
            800 if attacks and role != "duelist" else 0)
    integer(data["radius"], path + ".radius", 0, 100)
    integer(data["speed"], path + ".speed", 0 if role else 1, 0 if role else 400)
    integer(data["interval"], path + ".interval", int(attacks), 300 if attacks else 0)
    integer(data["windup"], path + ".windup", 0, data["interval"] - 1 if attacks else 0)
    require(type(data["air"]) is bool, path + ".air", "expected boolean")
    require(not role or not data["air"], path + ".air", "defenders must be grounded")


def unit(row, path, prefix, defender, source, format_version):
    identity, group = ("key", "group") if source else ("id", "groupId")
    fields = "role price holdTicks" if defender else group
    if format_version == 2:
        fields += " blockCapacity blockRange areaRadius" if defender else " blockCost"
    record(row, path, f"{identity} nameZh nameEn stats {fields}")
    name(row["nameZh"], path + ".nameZh")
    name(row["nameEn"], path + ".nameEn")
    result = row.copy()

    def qualify(field):
        value = result.pop(field)
        if not source:
            require(type(value) is str and value.startswith(prefix), f"{path}.{field}",
                    "expected an id in this package")
            value = value[len(prefix):]
        return prefix + key(value, f"{path}.{field}")

    result["id"] = qualify(identity)
    if defender:
        role = row["role"]
        require(role in ("tower", "duelist", "trap"), path + ".role", "unsupported role")
        integer(row["price"], path + ".price", 1, 2400)
        integer(row["holdTicks"], path + ".holdTicks", int(role == "trap"), 300 if role == "trap" else 0)
        if format_version == 2:
            tower = role == "tower"
            integer(row["blockCapacity"], path + ".blockCapacity", int(not tower), 0 if tower else 8)
            integer(row["blockRange"], path + ".blockRange", 0, 800 if role == "duelist" else 0)
            integer(row["areaRadius"], path + ".areaRadius", 0, 800 if tower else 0)
    else:
        result["groupId"] = qualify(group)
    stats(row["stats"], path + ".stats", row.get("role"))
    if format_version == 2 and not defender:
        integer(row["blockCost"], path + ".blockCost", 0, 0 if row["stats"]["air"] else 8)
    return result


def convert(doc, *, source):
    fields = "sourceVersion origin purpose units" if source else "formatVersion"
    record(doc, "$", fields + " id version dependencies defenders enemies")
    version = "sourceVersion" if source else "formatVersion"
    format_version = doc[version]
    integer(format_version, version, 1, 2)
    if source:
        require(doc["origin"] == "original", "origin", "expected original")
        name(doc["purpose"], "purpose")
        record(doc["units"], "units", " ".join(UNITS))
        for field, expected in UNITS.items():
            value = doc["units"][field]
            require(type(value) is type(expected) and value == expected, f"units.{field}",
                    f"expected {expected!r}")

    package(doc["id"], "id")
    integer(doc["version"], "version", 1, 2_147_483_647)
    for field in ("dependencies", "defenders", "enemies"):
        require(type(doc[field]) is list, field, "expected array")
    require(len(doc["dependencies"]) <= 15, "dependencies", "maximum 15")
    dependencies = {doc["id"]}
    for index, dep in enumerate(doc["dependencies"]):
        path = f"dependencies[{index}]"
        record(dep, path, "id version sha256")
        package(dep["id"], path + ".id")
        require(dep["id"] not in dependencies, path + ".id", "duplicate or self dependency")
        dependencies.add(dep["id"])
        integer(dep["version"], path + ".version", 1, 2_147_483_647)
        require(type(dep["sha256"]) is str and re.fullmatch(r"[0-9a-f]{64}", dep["sha256"]),
                path + ".sha256", "expected 64 lowercase hex digits")

    require(1 <= len(doc["defenders"]) + len(doc["enemies"]) <= 8,
            "defenders + enemies", "expected 1..8 units in total")
    result = {"formatVersion": format_version, "id": doc["id"], "version": doc["version"],
              "dependencies": doc["dependencies"]}
    ids = set()
    for side in ("defenders", "enemies"):
        result[side] = []
        for index, row in enumerate(doc[side]):
            path = f"{side}[{index}]"
            entry = unit(row, path, doc["id"] + ":", side == "defenders", source, format_version)
            require(entry["id"] not in ids, path + (".key" if source else ".id"), "duplicate unit id")
            ids.add(entry["id"])
            result[side].append(entry)
    return result


def parse(raw):
    def unique(pairs):
        obj = {}
        for field, value in pairs:
            require(field not in obj, field, "duplicate JSON key")
            obj[field] = value
        return obj

    text = raw.decode("utf-8")
    # Ignore JSON strings (including escaped quotes) when counting containers.
    depth = 0
    quoted = escaped = False
    for char in text:
        if escaped:
            escaped = False
        elif quoted and char == "\\":
            escaped = True
        elif char == '"':
            quoted = not quoted
        elif quoted:
            continue
        elif char in "[{":
            depth += 1
            require(depth <= 16, "$", "JSON nesting exceeds 16")
        elif char in "]}":
            depth -= 1
    return json.loads(text, object_pairs_hook=unique)


def encode(pack):
    text = json.dumps(pack, ensure_ascii=False, sort_keys=True, separators=(",", ":"), allow_nan=False)
    data = (text + "\n").encode("utf-8")
    require(len(data) <= LIMIT, "pack.json", f"maximum {LIMIT} bytes")
    digest = (hashlib.sha256(data).hexdigest() + "\n").encode("ascii")
    return data, digest


def present(path, kind):
    try:
        info = path.lstat()
    except FileNotFoundError:
        return False
    reparse = getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
    require(kind(info.st_mode) and not reparse, path, "unexpected file type, link or reparse point")
    return True


def previous(target, identity):
    # Only replace an intact, canonical two-file output for this same package.
    require({item.name for item in target.iterdir()} == set(FILES), target, "not a pack output")
    for filename, limit in zip(FILES, (LIMIT, 65)):
        path = target / filename
        require(present(path, stat.S_ISREG) and path.stat().st_size <= limit, path, "invalid previous output")
    data, digest = ((target / name).read_bytes() for name in FILES)
    pack = convert(parse(data), source=False)
    require(pack["id"] == identity and encode(pack) == (data, digest), target,
            "different package or noncanonical previous output")
    return data, digest


def publish(target, pack):
    payload = encode(pack)
    require(target.name and not target.name.startswith("."), target, "choose a visible package directory")
    for parent in reversed(target.parents):
        if not present(parent, stat.S_ISDIR):
            parent.mkdir()
    replacing = present(target, stat.S_ISDIR)
    if replacing and previous(target, pack["id"]) == payload:
        return payload[1]

    # All renames stay on one volume. A failed install restores the previous pair.
    work = Path(tempfile.mkdtemp(prefix=".pack-", dir=target.parent))
    new, old = work / "new", work / "old"
    discard = new
    try:
        new.mkdir()
        for filename, data in zip(FILES, payload):
            (new / filename).write_bytes(data)
        if replacing:
            target.rename(old)
        try:
            new.rename(target)
        except BaseException:
            if replacing:
                old.rename(target)
            raise
        discard = old
    finally:
        # Never recursively clean an output. A failed rollback leaves the backup intact.
        try:
            if discard.exists():
                for filename in FILES:
                    (discard / filename).unlink(missing_ok=True)
                discard.rmdir()
            work.rmdir()
        except OSError as error:
            print(f"warning: retained files in {work}: {error}", file=sys.stderr)
    return payload[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("author", type=Path, help="UTF-8 author JSON")
    parser.add_argument("target", type=Path, help="new directory or previous output for the same package")
    args = parser.parse_args()
    try:
        pack = convert(parse(args.author.read_bytes()), source=True)
        digest = publish(args.target.absolute(), pack)
    except (OSError, ValueError, RecursionError) as error:
        print(f"{args.author} -> {args.target}: {error}", file=sys.stderr)
        return 1
    print(f"{pack['id']} v{pack['version']}  {digest.decode('ascii').strip()}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
