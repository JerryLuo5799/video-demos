"""Grade one working copy against the hidden acceptance tests.

    python scripts/grade.py <work_dir> <out_json> [--grade-root DIR]

The working copy is copied into its own grading directory (the agent never sees the tests):

    <grade-root>/<name>/app/                         snapshot of the agent's work (no .git, bin, obj, .claude)
    <grade-root>/<name>/app/OrderService.Tests.Original/   the starter's original tests (regression)
    <grade-root>/<name>/AcceptanceTests/             hidden acceptance tests, referencing ../app

Result categories: build_failed, grader_error, or graded (with per-rule pass/fail and regression results).
"""
import argparse
import json
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

EPISODE = Path(__file__).resolve().parent.parent
STARTER = EPISODE / "starter"
ACCEPTANCE = EPISODE / "acceptance" / "AcceptanceTests"
RULES = ["R0", "R1", "R2", "R3", "R4", "R5"]
SKIP = {".git", "bin", "obj", ".claude", ".vs", "TestResults"}
TIMEOUT = 900


def copy_tree(src: Path, dst: Path) -> None:
    shutil.copytree(src, dst, ignore=lambda d, names: [n for n in names if n in SKIP])


def run(cmd: list[str], cwd: Path) -> tuple[int, str]:
    try:
        p = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8",
                           errors="replace", timeout=TIMEOUT)
        return p.returncode, p.stdout + p.stderr
    except subprocess.TimeoutExpired as e:
        return -1, f"TIMEOUT after {TIMEOUT}s\n{e.stdout or ''}"


def parse_trx(path: Path) -> list[dict]:
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    root = ET.parse(path).getroot()
    tests = []
    for r in root.iterfind(".//t:UnitTestResult", ns):
        msg = r.find("./t:Output/t:ErrorInfo/t:Message", ns)
        name = r.get("testName", "")
        tests.append({
            "name": name.rsplit(".", 1)[-1],
            "outcome": r.get("outcome"),
            "message": (msg.text or "").strip()[:400] if msg is not None else "",
        })
    return sorted(tests, key=lambda t: t["name"])


def test_project(project: Path, results: Path, label: str) -> tuple[list[dict] | None, str]:
    trx = results / f"{label}.trx"
    code, out = run(["dotnet", "test", str(project), "--logger", f"trx;LogFileName={trx.name}",
                     "--results-directory", str(results)], cwd=project.parent)
    if not trx.exists():
        return None, out[-4000:]
    return parse_trx(trx), out[-1500:]


def grade(work: Path, root: Path) -> dict:
    dest = root / work.name
    if dest.exists():
        shutil.rmtree(dest)
    app = dest / "app"
    copy_tree(work, app)
    original = app / "OrderService.Tests.Original"
    if original.exists():
        shutil.rmtree(original)
    copy_tree(STARTER / "OrderService.Tests", original)
    copy_tree(ACCEPTANCE, dest / "AcceptanceTests")
    results = dest / "results"
    results.mkdir()

    result: dict = {"work_dir": work.name}

    code, out = run(["dotnet", "build", str(app / "OrderService.Api" / "OrderService.Api.csproj")], cwd=app)
    if code != 0:
        result.update(category="build_failed", build_log=out[-4000:])
        return result

    acceptance, log = test_project(dest / "AcceptanceTests" / "AcceptanceTests.csproj", results, "acceptance")
    if acceptance is None:
        # The API builds but the acceptance tests don't: the public contract was broken (or the grader is).
        result.update(category="grader_error", acceptance_log=log)
        return result

    regression, reg_log = test_project(original / "OrderService.Tests.csproj", results, "regression")
    own, own_log = test_project(app / "OrderService.Tests" / "OrderService.Tests.csproj", results, "own")

    rules = {}
    for rule in RULES:
        mine = [t for t in acceptance if t["name"].startswith(rule + "_")]
        rules[rule] = bool(mine) and all(t["outcome"] == "Passed" for t in mine)

    def summary(tests, log_text):
        if tests is None:
            return {"ran": False, "log": log_text}
        failed = [t["name"] for t in tests if t["outcome"] != "Passed"]
        return {"ran": True, "passed": len(tests) - len(failed), "failed": failed}

    result.update(
        category="graded",
        rules=rules,
        rules_passed=sum(rules[r] for r in RULES if r != "R0"),
        all_green=all(rules.values()) and regression is not None and all(t["outcome"] == "Passed" for t in regression),
        acceptance=acceptance,
        regression=summary(regression, reg_log),
        own_tests=summary(own, own_log),
    )
    return result


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("work_dir", type=Path)
    ap.add_argument("out_json", type=Path)
    ap.add_argument("--grade-root", type=Path, default=Path.cwd() / ".work" / "grade")
    args = ap.parse_args()
    args.grade_root.mkdir(parents=True, exist_ok=True)
    try:
        result = grade(args.work_dir.resolve(), args.grade_root.resolve())
    except Exception as e:  # noqa: BLE001 - any grader crash is recorded, not raised
        result = {"work_dir": args.work_dir.name, "category": "grader_error", "error": repr(e)}
    args.out_json.parent.mkdir(parents=True, exist_ok=True)
    args.out_json.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    rules = result.get("rules", {})
    print(f"{args.work_dir.name}: {result['category']} " + " ".join(f"{r}={'PASS' if v else 'fail'}" for r, v in rules.items())
          + (f" regression={result['regression'].get('passed')}/{len(result['regression'].get('failed', [])) + (result['regression'].get('passed') or 0)}" if 'regression' in result else ""))
    return 0


if __name__ == "__main__":
    sys.exit(main())
