"""Fast offline tests. All written fixtures are disposable and live under this tree's local/."""
from contextlib import nullcontext, redirect_stderr, redirect_stdout
from io import StringIO
from copy import deepcopy
import json
import os
from pathlib import Path
import struct
import tempfile
import time
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET
import zlib

import capture
from common import Invalid, digest, git, load, local, rel, unity_only
from evidence import failed_source, read_run, steps_for
from gallery import select, window
from results import case_delta, cli_delta, core_output, editmode, first_diff, inspection_summary, trx
from review import compare_names
from traces import markers, pack_inputs, same_rows
from workflow import classify, in_scope, task_cards, workers
from workspace import (MANAGED, REQUIRED, RUNTIME, assemblies, assets, build_files, build_hashes,
                       check_build, check_dependencies, fingerprints)

TRX = """<TestRun xmlns="urn:tests"><Results>
<UnitTestResult testId="a" executionId="x" outcome="Passed" testName="one"/>
</Results><TestDefinitions><UnitTest id="a"><Execution id="x"/>
<TestMethod className="Demo.Tests.Count" name="Value(1)"/></UnitTest></TestDefinitions>
<ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0"/>
</ResultSummary></TestRun>"""
XML = """<test-run result="Passed" passed="1" total="1"><test-case fullname="Demo.Check(1)" result="Passed"/></test-run>"""
OUTPUT = """Passed!  - Failed: 0, Passed: 1, Skipped: 0, Total: 1
example:test  9x6  sites=a,b
  a = base:toy
wave=1 spawned=3
Victory  tick=42  health=3
"""
EVENTS = """HXLS_ACTIONS Passed sites=3
HXLS_LESSON Briefing Planning 0
HXLS_LESSON Completed Victory 70
HXLS_TUTORIAL Passed victory=70
HXLS_AUTHOR_EDIT Edit
HXLS_AUTHORED demo Briefing Planning 0
HXLS_AUTHORED demo Completed Victory 90
HXLS_AUTHORED Passed victory=90
"""
RECEIPTS = """HXLS_TRIGGER run=1 matched rule=tide fact=3 fired=0 tick=0
HXLS_TRIGGER run=1 confirm issue=None current=True rule=tide fact=3 fired=0 tick=0
"""


class Scratch(unittest.TestCase):
    def setUp(self):
        parent = local("acceptance")
        parent.mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(dir=parent, prefix="self-test-")
        self.addCleanup(self.temp.cleanup)
        self.folder = Path(self.temp.name)

    def put(self, name, data):
        path = self.folder / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data if isinstance(data, bytes) else data.encode())
        # Filesystem timestamps can be coarser than the monotonic launch interval.
        modified = time.time() + 1
        os.utime(path, (modified, modified))
        return path


class InputTests(Scratch):
    def test_no_empty_tool_run_or_skips(self):
        for text in ("Ran 0 tests in 0.020s\n\nOK\n", "Ran 2 tests in 0.01s\n\nOK (skipped=1)\n"):
            with self.assertRaises(Invalid):
                inspection_summary("Tools", self.put("Tools.txt", text))
        with self.assertRaises(Invalid):
            inspection_summary("Docs", self.put("Docs.txt", "no result"))

    def test_trx_identity_and_parameters(self):
        self.assertEqual(trx(ET.fromstring(TRX)), ["Demo.Tests.Count.Value(1)"])
        for old, new in [('executionId="x"', 'executionId="z"'), ('outcome="Passed"', 'outcome="Failed"'),
                         ('testId="a"', 'testId="missing"'), ('total="1"', 'total="2"'),
                         ('<Results>', '<Results><UnitTestResult testId="a" executionId="x" outcome="Passed"/>')]:
            with self.subTest(old=old), self.assertRaises(Invalid):
                trx(ET.fromstring(TRX.replace(old, new)))

    def test_editmode_rejects_bad_leaf_even_with_good_total(self):
        self.assertEqual(editmode(ET.fromstring(XML)), ["Demo.Check(1)"])
        for value in (XML.replace('1)" result="Passed"', '1)" result="Skipped"'),
                      XML.replace('total="1"', 'total="2"'), XML.replace("<test-run ", '<test-run failed="1" ')):
            with self.assertRaises(Invalid):
                editmode(ET.fromstring(value))

    def test_cli_uses_loadout_and_terminal_state(self):
        p = self.put("Core.txt", OUTPUT)
        self.assertEqual(core_output(p)["Replays"], {"example:test a=base:toy": "wave=1 spawned=3  Victory  tick=42  health=3"})
        for value in (OUTPUT + OUTPUT, OUTPUT.replace("Skipped: 0", "Skipped: 1"),
                      OUTPUT.replace("Victory", "Aborted"), OUTPUT + "Test Run Failed"):
            with self.assertRaises(Invalid):
                core_output(self.put("Core.txt", value))
        diff = cli_delta({"A": "Victory", "B": "Defeat"}, {"A": "Defeat", "C": "Victory"})
        self.assertEqual(diff, {"added": ["C"], "removed": ["B"], "changed": {"A": ["Victory", "Defeat"]}})

    def test_traces_do_not_hide_missing_tail(self):
        self.assertEqual(first_diff(["one", "two"], ["one"]), {"line": 2, "before": "two", "after": None})
        with self.assertRaisesRegex(Invalid, "第 2 行"):
            same_rows("events", ["a", "b"], ["a", "c"])
        with self.assertRaises(Invalid):
            markers(["HXLS_TUTORIAL Passed"], ["HXLS_LESSON"])

    def test_input_receipts_are_distinct_from_combat_and_legacy_results(self):
        notice = "HXLS_TRIGGER run=1 matched rule=tide fact=3 fired=0 tick=0"
        receipt = "HXLS_TRIGGER run=1 confirm issue=None current=True rule=tide fact=3 fired=0 tick=0"
        pack_inputs(["legacy"], ["old player"])
        with self.assertRaises(Invalid):
            pack_inputs(["missing"], ["absent"], required=True)
        pack_inputs([notice, receipt], ["HXLS_PACKS Passed", notice, receipt])
        for observed in ([], [notice], [notice, receipt, receipt], [notice, receipt.replace("tick=0", "tick=30")]):
            with self.assertRaises(Invalid):
                pack_inputs([notice, receipt], observed)
        with self.assertRaises(Invalid):
            pack_inputs([notice], [notice])

    def test_name_multiplicity_and_explicit_mapping(self):
        self.assertEqual(case_delta(["A", "A"], ["A", "B"]), {"added": ["B"], "removed": ["A"]})
        a, b = [dict(qualified=[], display=[name], count=1) for name in ("X(9)", "X(10)")]
        review = []
        compare_names(a, b, [], review)
        self.assertTrue(review)
        pair = dict(before="X(9)", after="X(10)", reason="schema moved")
        mapped = compare_names(a, b, [pair], [])
        self.assertEqual(mapped["removed"], [])
        self.assertEqual(mapped["raw"]["removed"], ["X(9)"])
        with self.assertRaises(Invalid):
            compare_names(a, b, [pair, pair], [])

    def test_no_escape_or_ambiguous_pin(self):
        with self.assertRaises(Invalid):
            local("../AGENTS.md")
        with self.assertRaises(Invalid):
            load(self.put("invalid.json", '{"id":1,"id":2}'))

    def test_window_pins_and_provenance(self):
        image = self.put("shots/a.jpg", b"sample")
        index = {"product": "one", "frames": [{"id": "a", "src": "a.jpg", "sha256": digest(image),
                                               "source": "desktop-synthetic-key"}]}
        spec = {"window": rel(self.put("shots/index.json", json.dumps(index)))}
        self.assertEqual(window(spec, {"Head": "one"}, 8)["sources"], {"desktop-synthetic-key": 1})
        with self.assertRaises(Invalid):
            window(spec, {"Head": "two"}, 8)
        self.put("shots/a.jpg", b"changed")
        with self.assertRaises(Invalid):
            window(spec, {"Head": "one"}, 8)

    def test_gallery_keeps_failures_and_bookmarks(self):
        frames = [dict(id=str(n), failure=n == 2, key=n == 4, source="window") for n in range(10)]
        self.assertEqual(select(frames, 2, []), ["0", "2", "4", "9"])
        self.assertEqual(select(frames, 1, ["8"]), ["2", "4", "8"])
        with self.assertRaises(Invalid):
            select(frames, 1, ["unknown"])


class PlanningTests(unittest.TestCase):
    def test_level_floor(self):
        matrix = [("docs/play.txt", "Inspect"), ("tools/acceptance/review.py", "Inspect"),
                  ("tests/Core.Tests/X.cs", "Core"), ("tools/Calibration/Program.cs", "Core"),
                  ("src/Core/Content/X.cs", "Unity"),
                  ("unity/Assets/_Project/Tests/EditMode/X.cs", "Unity"),
                  ("src/Core/Simulation/Clock.cs", "Player"),
                  ("src/Host/Storage/PackFiles.cs", "Studio"), ("tools/acceptance/runtime.json", "Player"),
                  ("tools/package.ps1", "Player"), ("unity/Assets/X.unity", "Studio"),
                  ("examples/new.json", "Studio"), ("unknown/file", "Studio")]
        for path, level in matrix:
            with self.subTest(path=path):
                self.assertEqual(classify([path], "light")["level"], level)
        self.assertTrue(classify(["README.md"], release=True)["extraViews"])

    def test_cross_module_and_downgrade(self):
        paths = ["unity/Assets/_Project/Runtime/Studio/Page.cs", "unity/Assets/_Project/Runtime/Hud.cs"]
        self.assertEqual(classify(paths[:1], "light")["tier"], "standard")
        self.assertEqual(classify(paths, "light")["tier"], "full")
        for touched in (["unity/Assets/_Project/Runtime/SharedUI/PlayerText.cs"],
                        ["unity/Assets/_Project/Runtime/Studio/Hxls.Studio.asmdef",
                         "unity/Assets/_Project/Runtime/BattleView/Hxls.BattleView.asmdef"]):
            self.assertEqual(classify(touched, "light")["tier"], "full")
        self.assertEqual(steps_for("Unity", False, False, False), ["Inspect", "Core", "Test"])

    def test_retry_rejects_unknown_and_shared_inputs(self):
        good = ["unity/Assets/_Project/UI/Hud.uss", "tools/unity.ps1"]
        self.assertTrue(unity_only(good))
        for value in ("tools/check.ps1", "unity/Packages/manifest.json", "tests/X.cs", "content/foo",
                      "unity/Assets/_Project/Runtime/MoonhookTrace.cs", "src/Core/X.cs", "global.json",
                      "unity/Assets/_Project/Runtime/PackFiles.cs", "unity/Assets/_Project/Runtime/InstalledPacks.cs.meta",
                      "unity/Assets/_Project/Runtime/Studio/DraftText.cs", "src/Host/Storage/DraftText.cs",
                      "unity/Assets/_Project/Foo.asmdef", "unity/Assets/_Project/Foo.asmdef.meta",
                      "tools/acceptance/capture.py"):
            with self.subTest(path=value):
                self.assertFalse(unity_only(good + [value]))

    def test_scopes_and_cross_role_conflicts(self):
        self.assertTrue(in_scope("src/Core/C.cs", ["src/Core/"]))
        self.assertFalse(in_scope("src/CoreOther/C.cs", ["src/Core/"]))
        config = {"base": "fixture", "workers": [{"id": name, "branch": name} for name in ("C", "D")]}
        def row(item, **_):
            return dict(id=item["id"], files=["overlap.cs"], guids={"same": "asset.meta"})
        with patch("workflow.revision", return_value="fixture"), patch("workflow.registered", return_value={}), \
                patch("workflow.inspect_worker", side_effect=row):
            self.assertEqual(len(workers(config, 2)["conflicts"]), 2)
            config["workers"][1]["id"] = "C"
            with self.assertRaises(Invalid):
                workers(config, 2)

    def test_short_cards_bind_one_base_and_disjoint_scopes(self):
        rows = [dict(id=r, branch="codex/" + r, task="校验 " + r, verify="对照反例",
                     allow=["src/" + r + "/"]) for r in ("C", "D")]
        cfg = {"base": "fixture", "goal": "共享约定", "workers": rows}
        roots = {item["branch"]: (Path(item["id"]), "fixture") for item in rows}

        def tree_git(cmd, *args, root):
            return {"rev-parse": "fixture", "branch": "codex/" + root.name, "status": ""}[cmd]

        with patch("workflow.revision", return_value="fixture"), patch("workflow.registered", return_value=roots), \
                patch("workflow.git", side_effect=tree_git):
            cards = task_cards(cfg)["cards"]
            self.assertEqual(list(cards), ["C", "D"])
            for value in ("codex/C", "fixture", "校验 C", "对照反例", "共享约定", "src/C/"):
                self.assertIn(value, cards["C"])
            self.assertNotIn("src/D/", cards["C"])
            for bad in ("src/c/nested.cs", "src/C", "src/", "../other", "/abs", "C:/file",
                        "x//file", ".Git/config", "x\\tool", "", "x/*"):
                rows[1]["allow"] = [bad]
                with self.subTest(path=bad), self.assertRaises(Invalid):
                    task_cards(cfg)
            rows[1]["allow"] = ["src/Distinct.cs"]
            roots["codex/D"] = (Path("D"), "advanced")
            with self.assertRaises(Invalid):
                task_cards(cfg)

    def test_short_card_rejects_unregistered_or_modified_tree(self):
        cfg = {"base": "fixture", "workers": [dict(id="D", branch="D", task="实战", verify="控制组",
                                                  allow=["files/"])]}
        roots = {}
        with patch("workflow.revision", return_value="fixture"), patch("workflow.registered", return_value=roots), \
                patch("workflow.git", side_effect=["D", "fixture", " M uncommitted"]):
            with self.assertRaisesRegex(Invalid, "未登记"):
                task_cards(cfg)
            roots["D"] = (Path("D"), "fixture")
            with self.assertRaisesRegex(Invalid, "本地改动"):
                task_cards(cfg)


class RuntimeTests(Scratch):
    def test_build_inventory_uses_tested_revision_and_cannot_drop_a_dll(self):
        baseline = {RUNTIME[name] for name in REQUIRED}
        partial = baseline | {RUNTIME["Hxls.Storage"], RUNTIME["Hxls.SharedUI"]}
        trees = {"old": baseline, "partial": partial, "complete": set(RUNTIME.values())}

        def listing(*args):
            self.assertEqual(args[0], "ls-tree")
            return "\0".join(trees[args[4]])

        with patch("workspace.git", side_effect=listing):
            for head, count in (("old", 6), ("partial", 8), ("complete", 10)):
                self.assertEqual(len(build_files(head)), count)
                for path in build_files(head):
                    self.put("builds/Windows/" + path, "fixture")
                hashes = build_hashes(self.folder, head)
                self.assertEqual(fingerprints(dict(Head=head, BuildHashes=hashes)), hashes)
                if head == "old":
                    old = hashes
            with self.assertRaises(Invalid):
                fingerprints(dict(Head="complete", BuildHashes=old))
            with self.assertRaises(Invalid):
                build_hashes(self.folder, "old")
            for name in RUNTIME:
                file = f"{MANAGED}{name}.dll"
                (self.folder / "builds/Windows" / file).unlink()
                with self.subTest(dll=name), self.assertRaisesRegex(Invalid, name):
                    build_hashes(self.folder, "complete")
                self.put("builds/Windows/" + file, "fixture")
            self.put("builds/Windows/" + MANAGED + "Hxls.Unreviewed.dll", "fixture")
            with self.assertRaisesRegex(Invalid, "Unreviewed"):
                build_hashes(self.folder, "complete")

    def test_assembly_boundaries_reject_hidden_or_forbidden_references(self):
        names = assemblies(RUNTIME.values())
        with self.assertRaises(Invalid):
            assemblies([*RUNTIME.values(), "src/Host/Unreviewed.asmdef"])
        with patch("workspace.git", return_value="\0".join(RUNTIME[n] for n in REQUIRED)):
            with self.assertRaisesRegex(Invalid, "移除"):
                assets(self.folder, [RUNTIME["Hxls.Storage"]])

        def define(name, refs=(), no_engine=True):
            self.put(RUNTIME[name], json.dumps(dict(name=name, references=refs, noEngineReferences=no_engine)))

        for name in names:
            define(name)
        define("Hxls.Studio", ["Hxls.Storage", "Unity.InputSystem"])
        check_dependencies(self.folder, names)
        for name in ("Hxls.Content", "Hxls.Simulation", "Hxls.Storage"):
            define(name, no_engine=False)
            with self.subTest(assembly=name), self.assertRaisesRegex(Invalid, "引擎"):
                check_dependencies(self.folder, names)
            define(name)
        for name, illegal in (("Hxls.Content", "Hxls.Simulation"), ("Hxls.Studio", "Hxls.BattleView"),
                              ("Hxls.Studio", "Hxls.Simulation"), ("Hxls.BattleView", "Hxls.Storage"),
                              ("Hxls.Storage", "Hxls.SharedUI"), ("Hxls.SharedUI", "Hxls.Player"),
                              ("Hxls.Studio", "GUID:abc")):
            define(name, [illegal])
            with self.subTest(assembly=name), self.assertRaisesRegex(Invalid, "引用方向"):
                check_dependencies(self.folder, names)
            define(name)


def png(width, height):
    def chunk(name, value):
        return struct.pack(">I", len(value)) + name + value + struct.pack(">I", zlib.crc32(name + value))
    header = struct.pack(">IIBBBBB", width, height, 1, 0, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) +
            chunk(b"IDAT", zlib.compress(bytes(((width + 7) // 8 + 1) * height))) + chunk(b"IEND", b""))


class CaptureTests(Scratch):
    """Use real parsers, archive code and receipts, with no external build or desktop."""
    def setUp(self):
        super().setUp()
        self.head = git("rev-parse", "HEAD")
        self.branch = git("branch", "--show-current") or "detached-test"
        self.proposal = dict(classify([], release=True), head=self.head, base=self.head, touched=[])
        self.calls = []
        self.failure = None

    def fake_host(self, folder, name, args):
        from traces import SIZES
        self.calls.append(name)
        (folder / (name + ".txt")).write_text("fixture", encoding="utf-8")
        if name == "Core":
            self.put("live/TestResults/core-tests.trx", TRX)
            trace = self.put("live/moonhook-core.trace", "clock\n")
            packs = self.put("live/packs-core.trace", "sample pack\n")
            contact = self.put("live/contact-core.trace", "aim\nhit\n")
            (folder / "Core.txt").write_text(OUTPUT + RECEIPTS + "Moonhook .NET trace SHA256 " + digest(trace) +
                                              "\nUnit packs .NET trace SHA256 " + digest(packs) +
                                              "\nContact .NET trace SHA256 " + digest(contact), encoding="utf-8")
        else:
            task = capture.TASKS[name][0]
            text = name + "\n"
            if name == "Test":
                self.put("live/EditMode.xml", XML)
            if name == "Build":
                text += "HXLS_BUILT fixture\n"
                for file in build_files(self.head):
                    self.put("builds/Windows/" + file, "fixture")
            if name == "Smoke":
                text += "HXLS_SMOKE Victory tick=42\n"
            if task == "Studio":
                text += "HXLS_STUDIO Passed\nHXLS_MOONHOOK Passed fixture\n"
                text += "HXLS_CONTACT Passed fixture\n"
                self.put("live/moonhook-unity.trace", "clock\n")
                self.put("live/contact-unity.trace", "aim\nhit\n")
            if name == "Headless":
                text += "HXLS_PACKS Passed fixture\n" + RECEIPTS
                self.put("live/packs-unity.trace", "sample pack\n")
            if task in ("Studio", "Actions"):
                text += EVENTS
            if name in SIZES:
                text += "HXLS_PREVIEW screen\n"
                self.put("live/screen.png", png(*SIZES[name]))
            self.put("live/" + task + ".log", text)
        return int(name == self.failure)

    def prepare(self, reuse=None, sha=None):
        with patch("capture.preflight", return_value=1), patch("capture.registered", return_value={}), \
                patch("capture.local", side_effect=lambda name: self.folder / "live" / name):
            return capture.prepare(self.proposal, self.branch, reuse, sha)

    def simulate(self, name, reuse=None):
        report, sequence = self.prepare(reuse, digest(reuse) if reuse else None)
        out = self.folder / name
        out.mkdir()
        with patch("capture.launch", side_effect=self.fake_host), patch("capture.ROOT", self.folder), \
                patch("capture.LOCAL", self.folder / "live"), patch("capture.idle"), \
                patch("capture.unity_lock", return_value=nullcontext()), patch("capture.assert_state"), \
                patch("capture.directory", return_value=out):
            with redirect_stdout(StringIO()) as stdout, redirect_stderr(StringIO()):
                path = capture.execute(report, sequence, reuse)
            self.assertEqual(stdout.getvalue(), "")
            return path

    def test_failure_fresh_retry_and_review(self):
        self.failure = "English"
        first = self.simulate("initial")
        receipt = digest(first)
        self.assertEqual(load(first)["FailedAt"], "English")
        self.assertTrue((first.parent / "English/screen.png").is_file())
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(first)))
        with self.assertRaises(Invalid):
            self.prepare(first, "bad-pin")
        with patch.dict(self.proposal, tier="standard", release=False), self.assertRaises(Invalid):
            self.prepare(first, receipt)
        self.failure = None
        self.calls.clear()
        retry = self.simulate("follow-up", first)
        self.assertEqual(load(retry)["Result"], "PASS", load(retry)["Error"])
        self.assertEqual(self.calls, list(capture.TASKS))
        self.assertEqual(digest(first), receipt)
        result = read_run(dict(report=rel(retry)))
        self.assertEqual([x["result"] for x in result["history"]], ["FAIL", "PASS"])
        self.assertIn("English", result["history"][0]["stepSeconds"])
        self.assertNotIn("English", result["history"][0]["steps"])
        self.assertIn("ReusedCore", result["history"][1]["stepSeconds"])
        self.assertNotIn("Core", result["history"][1]["stepSeconds"])
        self.assertEqual(result["net"]["count"], 1)
        self.assertEqual(result["views"], ["Headless", "Studio", "English", "zh960", "en1440"])
        self.assertEqual(result["packTrace"]["lines"], 1)
        self.assertEqual(result["packTrace"]["sha256"], digest(first.parent / "PacksCore.trace"))
        self.assertEqual(result["contactTrace"]["lines"], 2)
        self.assertEqual(result["contactTrace"]["sha256"], digest(first.parent / "ContactCore.trace"))
        for stage in ("Core", "Headless", "Studio", "English"):
            self.assertEqual(digest(retry.parent / f"Contact{stage}.trace"), result["contactTrace"]["sha256"])
        self.put("follow-up/PacksPlayer.trace", "mismatched player")
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(retry)))
        self.put("follow-up/PacksPlayer.trace", "sample pack\n")
        self.put("initial/Core.txt", "modified")
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(retry)))

    def test_failed_or_dirty_core_cannot_be_reused(self):
        self.failure = "Core"
        failed = self.simulate("core-fail")
        with self.assertRaises(Invalid):
            self.prepare(failed, digest(failed))
        self.failure = "Test"
        dirty = self.simulate("dirty")
        original = load(dirty)
        for key, value in [("CleanAfter", False), ("ChecksSHA256", "different"), ("Base", "bad")]:
            altered = self.put("dirty/report.json", json.dumps(dict(original, **{key: value})))
            with self.subTest(field=key), self.assertRaises(Invalid):
                self.prepare(altered, digest(altered))

    def test_contact_capture_requires_fresh_bytes_in_every_studio_run(self):
        create = self.fake_host

        def altered(folder, name, args):
            status = create(folder, name, args)
            if name == broken:
                if name == "Core":
                    (self.folder / "live/contact-core.trace").unlink()
                elif name == "English":
                    self.put("live/contact-unity.trace", "aim\r\nhit\r\n")
                else:
                    self.put("live/contact-unity.trace", "aim\nmiss\n")
            return status

        with patch.object(self, "fake_host", side_effect=altered):
            for broken, detail in (("Core", "contact-core.trace"), ("Headless", "首差第 2 行"),
                                   ("Studio", "首差第 2 行"), ("English", "字节不同")):
                with self.subTest(stage=broken):
                    report = load(self.simulate("invalid-" + broken))
                    self.assertEqual(report["Result"], "FAIL")
                    self.assertEqual(report["FailedAt"], broken)
                    self.assertIn(detail, report["Error"])

    def test_contact_review_rechecks_artifacts_log_binding_and_markers(self):
        path = self.simulate("evidence")
        original = load(path)
        self.assertEqual(original["Schema"], 4)
        for name, replacement, detail in (
            ("ContactHeadless.trace", "aim\nmiss\n", "首差第 2 行"),
            ("ContactStudio.trace", "aim\r\nhit\r\n", "字节不同"),
            ("ContactEnglish.trace", None, "缺少证据"),
            ("ContactCore.trace", "different\n", "摘要不匹配"),
            ("English.log", lambda s: s.replace("HXLS_CONTACT Passed fixture\n", ""), "通过标记缺失"),
            ("Studio.log", lambda s: s + "HXLS_CONTACT Passed twice\n", "通过标记缺失"),
            ("Core.txt", lambda s: s.replace("Contact .NET", "Other .NET"), "接敌轨迹与日志不符"),
        ):
            with self.subTest(artifact=name):
                artifact = path.parent / name
                saved = artifact.read_bytes()
                updated = deepcopy(original)
                if replacement is None:
                    artifact.unlink()
                else:
                    payload = replacement(saved.decode()) if callable(replacement) else replacement
                    self.put("evidence/" + name, payload)
                    updated["Artifacts"][name] = digest(artifact)
                self.put("evidence/report.json", json.dumps(updated))
                with self.assertRaisesRegex(Invalid, detail):
                    read_run(dict(report=rel(path)))
                self.put("evidence/" + name, saved)
        del original["ContactTraceSHA256"]
        self.put("evidence/report.json", json.dumps(original))
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(path)))

    def test_retry_cannot_skip_changed_or_absent_contact_reference(self):
        self.failure = "Test"
        failed = self.simulate("attempt")
        self.put("live/contact-core.trace", "unrelated\n")
        with self.assertRaises(Invalid):
            self.prepare(failed, digest(failed))
        self.put("live/contact-core.trace", "aim\nhit\n")
        (failed.parent / "ContactCore.trace").unlink()
        with self.assertRaises(Invalid):
            self.prepare(failed, digest(failed))

    def test_contact_comparison_preserves_the_first_change_across_versions(self):
        from review import compare
        path = self.simulate("diff")
        current = read_run(dict(report=rel(path)))
        previous = deepcopy(current)
        old = self.put("original.trace", "aim\nmiss\n")
        previous["contactTrace"].update(path=rel(old), sha256=digest(old))
        previous["packTrace"].update(path=rel(old), sha256=digest(old))
        previous["packInputs"][1] = previous["packInputs"][1].replace("tick=0", "tick=8")
        review = []
        change = compare(previous, current, [], review)
        self.assertEqual(change["contactTrace"], dict(line=2, before="miss", after="hit"))
        self.assertEqual(change["packTrace"]["line"], 1)
        self.assertEqual(change["packInputs"]["line"], 2)
        self.assertTrue(any("接敌" in item for item in review))

    def test_schema_three_remains_readable_without_new_contact_artifacts(self):
        path = self.simulate("old")
        report = load(path)
        del report["ContactTraceSHA256"]
        for name in ("Core", "Headless", "Studio", "English"):
            (path.parent / ("Contact" + name + ".trace")).unlink()
            log = path.parent / (name + (".txt" if name == "Core" else ".log"))
            kept = [line for line in log.read_text().splitlines()
                    if not line.startswith(("HXLS_CONTACT ", "Contact .NET trace SHA256 "))]
            self.put("old/" + log.name, "\n".join(kept) + "\n")
        report["Artifacts"] = capture.hashes(path.parent)
        self.put("old/report.json", json.dumps(report))
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(path)))
        report["Schema"] = 3
        self.put("old/report.json", json.dumps(report))
        result = read_run(dict(report=rel(path)))
        self.assertNotIn("contactTrace", result)
        self.assertEqual(result["packTrace"]["lines"], 1)

    def test_freshness_and_failed_source_scope(self):
        self.put("live/stale.xml", XML)
        with patch("capture.LOCAL", self.folder / "live"), self.assertRaises(Invalid):
            capture.archive(self.folder, "stale.xml", "old.xml", time.time_ns() + 10**10)
        self.failure = "Studio"
        failed = self.simulate("studio")
        target = deepcopy(load(failed))
        with patch("evidence.same_lineage", return_value=["tests/reverted.cs"]), self.assertRaises(Invalid):
            failed_source(failed, target, live=True)

    def test_offline_review_cannot_accept_partial_build_fingerprints(self):
        path = self.simulate("incomplete")
        report = load(path)
        del report["BuildHashes"][MANAGED + "Hxls.Player.dll"]
        self.put("incomplete/report.json", json.dumps(report))
        with self.assertRaisesRegex(Invalid, "构建指纹"):
            read_run(dict(report=rel(path)))

    def test_fresh_complete_record_and_tampered_result(self):
        report = self.simulate("complete")
        self.assertEqual(load(report)["Result"], "PASS", load(report)["Error"])
        self.assertEqual(self.calls, ["Core", *capture.TASKS])
        self.assertEqual(list(load(report)["StepSeconds"]), ["Inspect", "Core", *capture.TASKS, "Checks"])
        self.assertTrue(all(v >= 0 for v in load(report)["StepSeconds"].values()))
        self.assertEqual(len(read_run(dict(report=rel(report)))["history"]), 1)
        from review import review_run
        replay = review_run(dict(report=rel(report)), None, 1, tier="light")
        self.assertTrue(replay["plan"]["release"])
        self.assertEqual(replay["plan"]["tier"], "full")
        with patch("workspace.ROOT", self.folder):
            self.assertEqual(len(check_build(load(report))), len(build_files(self.head)))
            self.put("builds/Windows/HxlsNext.exe", "replaced")
            with self.assertRaises(Invalid):
                check_build(load(report))
        self.put("complete/EditMode.xml", XML.replace("Demo.Check", "Other.Check"))
        with self.assertRaises(Invalid):
            read_run(dict(report=rel(report)))
