"""Parse original test and replay results, not just totals in a handoff."""
from collections import Counter
import re
import xml.etree.ElementTree as ET
from itertools import zip_longest

from common import read, require


def inspection_summary(name, path):
    lines = read(path).splitlines()
    if name == "Docs":
        matches = [line for line in lines if line.startswith("Docs OK.")]
        require(len(matches) == 1, "文档自检缺少结束记录")
        return matches[0]
    matches = [s for s in lines if re.fullmatch(r"Ran [1-9]\d* tests? in [0-9.]+s", s)]
    require(name == "Tools" and len(matches) == 1 and lines[-1] == "OK", "工具自测为空、跳过或未通过")
    return matches[0] + " · OK"


def tests(path):
    if path.suffix.lower() == ".trx":
        return trx(ET.parse(path).getroot())
    return editmode(ET.parse(path).getroot())


def editmode(root):
    cases = root.findall(".//test-case")
    require(root.tag == "test-run" and root.get("result") == "Passed" and cases
            and root.get("total") == root.get("passed") == str(len(cases))
            and all(root.get(k, "0") == "0" for k in ("skipped", "failed", "inconclusive")),
            "EditMode 结果有失败、跳过或数量不符")
    names = []
    for case in cases:
        name = case.get("fullname")
        require(name and case.get("result") == "Passed", f"EditMode 未通过 {name}")
        names.append(name)
    return sorted(names)


def trx(root):
    summary = root.find("{*}ResultSummary")
    require(root.tag.split("}")[-1] == "TestRun" and summary is not None and summary.get("outcome") in ("Completed", "Passed"),
            "TRX 缺少成功汇总")
    counts = summary.find("{*}Counters")
    definitions = {}
    for test in root.findall(".//{*}UnitTest"):
        token, method = test.find("{*}Execution"), test.find("{*}TestMethod")
        key = test.get("id")
        require(key and key not in definitions and token is not None and token.get("id")
                and method is not None and method.get("className") and method.get("name"),
                f"TRX 定义缺失或重复 {key}")
        definitions[key] = (token.get("id"), method.get("className") + "." + method.get("name"))
    require(definitions and counts is not None and all(
        counts.get(k) == str(len(definitions)) for k in ("passed", "total", "executed"))
        and all(counts.get(k, "0") == "0" for k in ("failed", "notExecuted", "aborted", "error",
                                                     "timeout", "inconclusive", "notRunnable")),
        "TRX 失败、跳过、空集或总数不符")
    names, executions = [], set()
    for result in root.findall(".//{*}UnitTestResult"):
        token, name = definitions.pop(result.get("testId"), (None, None))
        require(token and result.get("executionId") == token and token not in executions
                and result.get("outcome") == "Passed", f"TRX 失败、身份不符或重复 {result.get('testName')}")
        executions.add(token)
        names.append(name)
    require(not definitions, "TRX 缺少实际执行结果")
    return sorted(names)


def core_output(path):
    count, scenarios, key, wave = 0, {}, None, ""
    for line in read(path).splitlines():
        require(not re.match(r"\s*(Failed!|Failed\s+|Build FAILED|Test Run Failed)", line),
                f"Core 日志有失败 {line}")
        if line.strip().startswith("Passed!"):
            match = re.match(r"\s*Passed!\s+-\s+Failed:\s*0,\s+Passed:\s*(\d+),\s+"
                             r"Skipped:\s*0,\s+Total:\s*(\d+)\b", line)
            require(match and match[1] == match[2], f"Core 数量或跳过项异常 {line}")
            count += int(match[1])
        elif match := re.match(r"^([\w.-]+:[\w.-]+)\s+\d+x\d+\s+", line):
            key, wave = match[1], ""
        elif key and (match := re.fullmatch(r"\s+(\S+) = (\S+)", line)):
            key += f" {match[1]}={match[2]}"
        elif line.startswith("wave="):
            wave = line + "  "
        elif re.match(r"^(Victory|Defeat)\s+tick=", line):
            require(key and key not in scenarios, f"缺少输入或重复 CLI 阵容 {key}")
            scenarios[key], key = wave + line, None
    require(count and scenarios, "Core 日志缺少测试汇总或 CLI 结果")
    return {"Tests": count, "Replays": scenarios}


def first_diff(left, right):
    for line, (before, after) in enumerate(zip_longest(left, right), 1):
        if before != after:
            return {"line": line, "before": before, "after": after}
    return None


def case_delta(old, new):
    # Counters preserve repeated display names and parameter multiplicity.
    a, b = Counter(old), Counter(new)
    return {"added": sorted((b - a).elements()), "removed": sorted((a - b).elements())}


def cli_delta(old, new):
    return {"added": sorted(new.keys() - old.keys()), "removed": sorted(old.keys() - new.keys()),
            "changed": {k: [old[k], new[k]] for k in sorted(old.keys() & new.keys()) if old[k] != new[k]}}
