"""Check that the hidden acceptance tests are themselves right, without calling any model.

    python scripts/verify.py [--work DIR]

- the starter (no cancel feature) fails every rule R0–R5;
- the reference implementation (acceptance/reference.patch) passes every rule and all regression tests;
- each mutant (acceptance/mutants/Rn.patch = the reference with rule Rn broken) fails Rn and only Rn.

Writes out/verify.txt.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import grade  # noqa: E402

EPISODE = grade.EPISODE
RULES = grade.RULES


def fresh_copy(dst: Path, patches: list[Path]) -> Path:
    if dst.exists():
        shutil.rmtree(dst)
    grade.copy_tree(grade.STARTER, dst)
    for patch in patches:
        # The copy sits inside this repository (.work/), where `git apply` would resolve the patch's paths
        # from the repository root and silently skip them; stop git from finding the outer repository.
        env = {**os.environ, "GIT_CEILING_DIRECTORIES": str(dst.parent)}
        subprocess.run(["git", "apply", "--whitespace=nowarn", str(patch)], cwd=dst, check=True, env=env)
    if patches and not any("cancel" in f.read_text(encoding="utf-8", errors="ignore").lower()
                           for f in dst.rglob("*.cs")):
        sys.exit(f"{dst.name}: patch applied nothing")
    return dst


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--work", type=Path, default=EPISODE / ".work" / "verify")
    args = ap.parse_args()
    work = args.work.resolve()
    reference = EPISODE / "acceptance" / "reference.patch"
    cases = [("starter", [], set())]
    cases.append(("reference", [reference], set(RULES)))
    for rule in RULES[1:]:
        # A mutant patch is a full diff from the starter, not a diff on top of the reference.
        cases.append((f"mutant-{rule}", [EPISODE / "acceptance" / "mutants" / f"{rule}.patch"], set(RULES) - {rule}))

    lines, ok = [], True
    for name, patches, expected_pass in cases:
        copy = fresh_copy(work / "copies" / name, patches)
        result = grade.grade(copy, work / "grade")
        if result["category"] != "graded":
            lines.append(f"{name:<11} {result['category']}  EXPECTED graded")
            ok = False
            continue
        passed = {r for r, v in result["rules"].items() if v}
        reg = result["regression"]
        good = passed == expected_pass and reg.get("ran") and not reg.get("failed")
        ok &= bool(good)
        marks = " ".join(f"{r}={'PASS' if r in passed else 'fail'}" for r in RULES)
        lines.append(f"{name:<11} {marks}  regression {reg.get('passed')}/{reg.get('passed', 0) + len(reg.get('failed', []))}  {'OK' if good else 'UNEXPECTED'}")

    lines.append("verify: " + ("all as expected" if ok else "UNEXPECTED RESULTS"))
    text = "\n".join(lines) + "\n"
    print(text, end="")
    out = EPISODE / "out" / "verify.txt"
    out.parent.mkdir(exist_ok=True)
    out.write_text(text, encoding="utf-8")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
