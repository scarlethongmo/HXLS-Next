"""Run with python -B -m unittest discover -s tools/Pack."""

import unittest
from pathlib import Path

if __package__:
    from . import build
else:
    import build


SAMPLES = Path(__file__).resolve().parents[2] / "content" / "step47"


def author(name):
    return build.parse((SAMPLES / "author" / (name + ".json")).read_bytes())


def mixed():
    doc = author("jetty")
    doc.update(sourceVersion=2, id="quay", version=7, enemies=author("shoal")["enemies"])
    doc["defenders"][0].update(blockCapacity=3, blockRange=125, areaRadius=0)
    doc["defenders"][1].update(blockCapacity=0, blockRange=0, areaRadius=100)
    doc["enemies"][0].update(key="fast", blockCost=0)
    doc["enemies"][1].update(blockCost=2)
    return doc


class PackBuildTests(unittest.TestCase):
    def test_v1_output_and_digests_are_unchanged(self):
        for package in ("jetty", "shoal"):
            directory = SAMPLES / "packs" / package
            generated = build.encode(build.convert(author(package), source=True))
            self.assertEqual(generated, tuple((directory / name).read_bytes() for name in build.FILES))

    def test_v2_keeps_capabilities_when_reopening_a_generated_pack(self):
        pack = build.convert(mixed(), source=True)
        manifest, digest = build.encode(pack)
        reopened = build.convert(build.parse(manifest), source=False)
        self.assertEqual((manifest, digest), build.encode(reopened))
        self.assertEqual((reopened["formatVersion"], reopened["version"]), (2, 7))
        self.assertEqual([(d["id"], d["blockCapacity"], d["blockRange"], d["areaRadius"])
                          for d in reopened["defenders"]], [("quay:guard", 3, 125, 0), ("quay:lamp", 0, 0, 100)])
        self.assertEqual([e["blockCost"] for e in reopened["enemies"]], [0, 2])

    def test_v1_and_v2_require_their_own_fields(self):
        for side, field in (("defenders", "blockCapacity"), ("defenders", "blockRange"),
                            ("defenders", "areaRadius"), ("enemies", "blockCost")):
            doc = mixed()
            del doc[side][0][field]
            with self.assertRaisesRegex(ValueError, field + ": required"):
                build.convert(doc, source=True)
            old = author("jetty" if side == "defenders" else "shoal")
            old[side][0][field] = 0
            with self.assertRaisesRegex(ValueError, field + ": unknown field"):
                build.convert(old, source=True)

    def test_role_ranges_and_integer_types_apply_to_inputs_and_previous_outputs(self):
        for source in (True, False):
            doc = mixed() if source else build.convert(mixed(), source=True)
            guard, lamp = doc["defenders"]
            fast, heavy = doc["enemies"]
            fast["stats"]["air"] = True
            build.convert(doc, source=source)
            for row, field, invalid in (
                (guard, "blockCapacity", [0, 9, True, 2.0]),
                (guard, "blockRange", [-1, 801, "30"]),
                (guard, "areaRadius", [1]),
                (lamp, "blockCapacity", [1]),
                (lamp, "blockRange", [1]),
                (lamp, "areaRadius", [-1, 801, None]),
                (fast, "blockCost", [1]),
                (heavy, "blockCost", [-1, 9, 0.5, False]),
            ):
                old = row[field]
                for value in invalid:
                    row[field] = value
                    with self.assertRaisesRegex(ValueError, field + ": expected integer"):
                        build.convert(doc, source=source)
                row[field] = old
