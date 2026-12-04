"""Run the experiment: three conditions, Claude Code headless, hidden acceptance tests.

    python scripts/run_trials.py schedule                 # write out/schedule.json (randomized blocks)
    python scripts/run_trials.py one <condition> <name>   # one trial, e.g. one ask pilot-ask
    python scripts/run_trials.py all                      # every scheduled trial not done yet

Conditions:
    direct  one-sentence need + shared implementation prompt; no questions.
    ask     same need and implementation prompt; before implementing it may ask the product owner.
    skills  mattpocock/skills (pinned): /grill-with-docs -> /to-spec -> /implement, same product owner.

Then every condition: grade (round 0 = before any feedback), and up to 3 fix rounds that send only the
failing test names and messages.

Environment:
    WORK_DIR      where working copies, configs and raw logs go (default: <temp>/cf). Must be outside
                  this repository, so the agent cannot find the hidden tests by walking up directories.
    MP_SKILLS     a checkout of github.com/mattpocock/skills at SKILLS_SHA (default: $WORK_DIR/mp-skills;
                  cloned automatically if missing).
    CLAUDE_CREDENTIALS  credentials file copied into each run's empty config dir
                  (default: ~/.claude/.credentials.json). It is copied in before every call, and if
                  Claude Code refreshed the token during the call the new one is written back:
                  a refresh rotates the refresh token, so a stale copy would log every later run out.
"""
import json
import os
import random
import re
import shutil
import subprocess
import sys
import tempfile
import time
from datetime import datetime, timezone
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import grade  # noqa: E402
import product_owner as po  # noqa: E402

EPISODE = grade.EPISODE
REPO = EPISODE.parent
TASK = EPISODE / "task"
OUT = EPISODE / "out"
WORK = Path(os.environ.get("WORK_DIR", Path(tempfile.gettempdir()) / "cf")).resolve()
MP_SKILLS = Path(os.environ.get("MP_SKILLS", WORK / "mp-skills"))
CREDENTIALS = Path(os.environ.get("CLAUDE_CREDENTIALS", Path.home() / ".claude" / ".credentials.json"))

SKILLS_REPO = "https://github.com/mattpocock/skills.git"
SKILLS_SHA = "58af1d77d729302e277e034758973e42561a63f8"
SKILLS = ["engineering/grill-with-docs", "productivity/grilling", "engineering/domain-modeling",
          "engineering/to-spec", "engineering/implement", "engineering/tdd", "engineering/code-review",
          "engineering/codebase-design"]
CONDITIONS = ["direct", "ask", "skills"]
BLOCKS = 10
SEED = 20261204

MODEL = "sonnet"
MAX_CLARIFY_ROUNDS = 6
MAX_FIX_ROUNDS = 3
MAX_NUDGES = 2
TURNS = {"clarify": 40, "spec": 40, "implement": 100, "fix": 60, "po": 1}
CALL_TIMEOUT = 60 * 60
DISALLOWED = ["WebFetch", "WebSearch", "CronCreate", "CronDelete", "CronList", "RemoteTrigger",
              "PushNotification", "ScheduleWakeup", "Workflow", "DesignSync", "SendMessage",
              "ShareOnboardingGuide", "ListAgents", "EnterWorktree", "ExitWorktree"]

# Anything here in a tool call or tool result means the agent saw hidden material.
LEAK_PATTERNS = ["CF-CANARY-7f3a91", "video-demos", "clarify-first", "po-answers", "business-rules", "AcceptanceTests",
                 "reference.patch", "mutants"]

NEED = (TASK / "need.md").read_text(encoding="utf-8").strip()
IMPLEMENT = (TASK / "implement-prompt.md").read_text(encoding="utf-8")

ASK_PROMPT = f"""Before implementing the feature below, you can ask the product owner questions about it. \
Read the code first if that helps. Do not change any files yet.

Ask your questions as a numbered list in your reply; the product owner answers each one. \
When you have no more questions, reply with exactly: NO MORE QUESTIONS

## Feature

{NEED}"""

CLARIFICATIONS = {
    "direct": "",
    "ask": "\nUse the product owner's answers from this conversation.\n",
    "skills": "\nThe spec you wrote contains what was agreed with the product owner.\n",
}
NUDGE = "Proceed with your best judgment; do not wait for confirmation. Commit your work when done."
SEAMS_OK = "Yes, those seams are fine. Go ahead."


class ApiError(RuntimeError):
    """Claude Code could not reach the model (authentication, usage limit, outage): not a result."""


def expires(path: Path) -> int:
    try:
        return int(json.loads(path.read_text(encoding="utf-8"))["claudeAiOauth"]["expiresAt"])
    except (OSError, ValueError, KeyError, TypeError):
        return 0


def credentials_in(cfg: Path) -> None:
    shutil.copy2(CREDENTIALS, cfg / ".credentials.json")


def credentials_back(cfg: Path) -> None:
    """If the call refreshed the token, the old refresh token is now dead: write the new one back."""
    mine = cfg / ".credentials.json"
    if expires(mine) > expires(CREDENTIALS):
        tmp = CREDENTIALS.with_suffix(".tmp")
        shutil.copy2(mine, tmp)
        os.replace(tmp, CREDENTIALS)


def api_failure(result: dict, rc: int, stdout: str) -> str | None:
    """Text of an API-level failure (no model work happened), else None."""
    if result.get("is_error") and (result.get("terminal_reason") == "api_error" or not result.get("modelUsage")):
        return str(result.get("result") or result.get("terminal_reason"))
    if not result and rc not in (0, -1):
        return f"exit {rc} with no result event"
    if "authentication_failed" in stdout:
        return "authentication_failed"
    return None


def now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def clean_env(config_dir: Path) -> dict:
    env = {k: v for k, v in os.environ.items() if not k.startswith(("CLAUDE", "ANTHROPIC"))}
    env["CLAUDE_CONFIG_DIR"] = str(config_dir)
    env["PYTHONUTF8"] = "1"
    return env


class Trial:
    def __init__(self, condition: str, name: str):
        self.condition, self.name = condition, name
        self.dir = WORK / "runs" / name
        self.ws = self.dir / "ws"
        self.cfg = self.dir / "cfg"
        self.raw = self.dir / "raw.jsonl"
        self.session: str | None = None
        self.calls: list[dict] = []
        self.dialogue: list[dict] = []
        self.rounds: list[dict] = []
        self.base = ""

    # ---------- setup ----------

    def setup(self) -> None:
        if self.dir.exists():
            shutil.rmtree(self.dir)
        self.dir.mkdir(parents=True)
        grade.copy_tree(grade.STARTER, self.ws)
        self.git("init", "-q", "-b", "main")
        self.git("config", "core.autocrlf", "false")
        self.git("config", "user.name", "agent")
        self.git("config", "user.email", "agent@example.invalid")
        self.git("add", "-A")
        self.git("commit", "-qm", "starter")
        if self.condition == "skills":
            install_skills(self.ws)
            self.git("add", "-A")
            self.git("commit", "-qm", "install mattpocock/skills (pinned) + setup overlay")
        self.base = self.git("rev-parse", "HEAD").strip()
        self.cfg.mkdir()
        credentials_in(self.cfg)

    def git(self, *args: str) -> str:
        return subprocess.run(["git", *args], cwd=self.ws, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", check=True).stdout

    # ---------- calling Claude Code ----------

    def claude(self, prompt: str, stage: str, resume: bool = True) -> str:
        cmd = ["claude", "-p", prompt, "--model", MODEL, "--output-format", "stream-json", "--verbose",
               "--permission-mode", "bypassPermissions", "--max-turns", str(TURNS[stage]),
               "--disallowedTools", *DISALLOWED]
        if resume and self.session:
            cmd += ["--resume", self.session]
        started = time.time()
        credentials_in(self.cfg)
        try:
            p = subprocess.run(cmd, cwd=self.ws, env=clean_env(self.cfg), capture_output=True, text=True,
                               encoding="utf-8", errors="replace", timeout=CALL_TIMEOUT, stdin=subprocess.DEVNULL)
            stdout, rc, err = p.stdout, p.returncode, p.stderr[-2000:]
        except subprocess.TimeoutExpired as e:
            stdout = e.stdout.decode("utf-8", "replace") if isinstance(e.stdout, bytes) else (e.stdout or "")
            rc, err = -1, f"TIMEOUT after {CALL_TIMEOUT}s"
        wall = time.time() - started
        credentials_back(self.cfg)
        with self.raw.open("a", encoding="utf-8") as f:
            f.write(json.dumps({"type": "call", "stage": stage, "at": now(), "prompt": prompt}) + "\n")
            f.write(stdout if stdout.endswith("\n") or not stdout else stdout + "\n")
        # A call can end with several result events (e.g. when a background subagent finishes after the
        # first reply). Cost, API time and model usage in the last one are cumulative for the whole call;
        # num_turns is per segment, so it is summed. The reply to act on is the last result's text.
        results = []
        for line in stdout.splitlines():
            try:
                e = json.loads(line)
            except json.JSONDecodeError:
                continue
            if e.get("type") == "system" and e.get("subtype") == "init":
                self.session = e.get("session_id") or self.session
            if e.get("type") == "result":
                results.append(e)
        result = results[-1] if results else {}
        self.session = result.get("session_id") or self.session
        self.calls.append({
            "stage": stage, "rc": rc, "stderr": err if rc else "", "wall_s": round(wall, 1),
            "subtype": result.get("subtype"), "num_turns": sum(r.get("num_turns") or 0 for r in results),
            "result_events": len(results),
            "duration_api_ms": result.get("duration_api_ms"), "cost_usd": result.get("total_cost_usd"),
            "usage": result.get("usage"), "model_usage": result.get("modelUsage"),
        })
        if (fail := api_failure(result, rc, stdout)):
            raise ApiError(f"{stage}: {fail}")
        return result.get("result") or ""

    def classify(self, message: str) -> list[dict]:
        """The product owner's single model call: map open questions to rule IDs."""
        cfg_ws = self.dir / "po-ws"
        cfg_ws.mkdir(exist_ok=True)
        cmd = ["claude", "-p", po.build_prompt(message), "--model", MODEL, "--output-format", "json",
               "--max-turns", "1", "--tools", ""]
        for attempt in range(2):
            started = time.time()
            credentials_in(self.cfg)
            p = subprocess.run(cmd, cwd=cfg_ws, env=clean_env(self.cfg), capture_output=True, text=True,
                               encoding="utf-8", errors="replace", timeout=600, stdin=subprocess.DEVNULL)
            # stdout can hold more than one JSON object (one per line); the last result object is the answer.
            objects = []
            for line in p.stdout.splitlines():
                try:
                    objects.append(json.loads(line))
                except json.JSONDecodeError:
                    continue
            results = [o for o in objects if isinstance(o, dict) and o.get("type") == "result"]
            out = results[-1] if results else {}
            self.calls.append({
                "stage": "po", "rc": p.returncode, "wall_s": round(time.time() - started, 1),
                "subtype": out.get("subtype"), "num_turns": out.get("num_turns"), "attempt": attempt,
                "duration_api_ms": out.get("duration_api_ms"), "cost_usd": out.get("total_cost_usd"),
                "usage": out.get("usage"), "model_usage": out.get("modelUsage"),
            })
            credentials_back(self.cfg)
            if (fail := api_failure(out, p.returncode, p.stdout)):
                raise ApiError(f"po: {fail}")
            try:
                return po.parse_classification(out.get("result") or "")
            except (ValueError, json.JSONDecodeError) as e:
                (self.dir / f"po-error-{len(self.calls)}.txt").write_text(f"{e}\n---\n{p.stdout}\n---\n{p.stderr}", encoding="utf-8")
        raise RuntimeError("product owner classification failed twice")

    def po_reply(self, message: str, stage: str) -> po.Reply:
        if stage == "ask" and message.strip().endswith("NO MORE QUESTIONS"):
            reply = po.Reply(text=None)
        else:
            reply = po.answer(self.classify(message), ANSWERS)
        self.dialogue.append({"agent": message, "questions": reply.questions, "po": reply.text,
                              "disclosed": reply.disclosed})
        return reply

    # ---------- conditions ----------

    def run(self) -> None:
        self.setup()
        started = time.time()
        getattr(self, f"run_{self.condition}")()
        self.grade_and_fix()
        self.finish(time.time() - started)

    def implement_prompt(self) -> str:
        return IMPLEMENT.replace("{NEED}", NEED).replace("{CLARIFICATIONS}", CLARIFICATIONS[self.condition])

    def implement(self, prompt: str, resume: bool) -> None:
        reply = self.claude(prompt, "implement", resume=resume)
        for _ in range(MAX_NUDGES):
            committed = self.git("rev-list", "--count", f"{self.base}..HEAD").strip() != "0"
            if committed or not reply.rstrip().endswith("?"):
                break
            reply = self.claude(NUDGE, "implement")

    def run_direct(self) -> None:
        self.implement(self.implement_prompt(), resume=False)

    def run_ask(self) -> None:
        message = self.claude(ASK_PROMPT, "clarify", resume=False)
        for _ in range(MAX_CLARIFY_ROUNDS):
            reply = self.po_reply(message, "ask")
            if reply.text is None:
                break
            message = self.claude(reply.text + "\n\nAsk more questions, or reply with exactly: NO MORE QUESTIONS",
                                  "clarify")
        self.implement(self.implement_prompt(), resume=True)

    def run_skills(self) -> None:
        message = self.claude(f"/grill-with-docs {NEED}", "clarify", resume=False)
        for _ in range(MAX_CLARIFY_ROUNDS):
            reply = self.po_reply(message, "skills")
            if reply.text is None:
                break
            message = self.claude(reply.text, "clarify")
            if reply.confirm_only:
                break
        message = self.claude("/to-spec", "spec")
        for _ in range(MAX_NUDGES):
            if find_spec(self.ws) or not message.rstrip().endswith("?"):
                break
            message = self.claude(SEAMS_OK, "spec")
        spec = find_spec(self.ws)
        target = spec.relative_to(self.ws).as_posix() if spec else "the spec you just wrote"
        self.implement(f"/implement {target}\n\n" + self.implement_prompt(), resume=True)

    # ---------- grading and fix rounds ----------

    def snapshot_diff(self, label: str) -> Path:
        self.git("add", "-A")
        diff = self.git("diff", "--cached", self.base, "--", ".", ":(exclude).scratch")
        scratch = self.git("diff", "--cached", self.base, "--", ".scratch")
        path = self.dir / f"diff-{label}.patch"
        path.write_text(diff, encoding="utf-8")
        if scratch:
            (self.dir / f"scratch-{label}.patch").write_text(scratch, encoding="utf-8")
        return path

    def grade_round(self, n: int) -> dict:
        self.snapshot_diff(f"round{n}")
        grade_root = Path(tempfile.gettempdir()) / "cf-grade"
        try:
            result = grade.grade(self.ws, grade_root)
        finally:
            # The grading copy holds the hidden tests: remove it before the agent runs again.
            shutil.rmtree(grade_root / self.ws.name, ignore_errors=True)
        result["round"] = n
        (self.dir / f"grade-round{n}.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
        self.rounds.append(result)
        return result

    def grade_and_fix(self) -> None:
        result = self.grade_round(0)
        for n in range(1, MAX_FIX_ROUNDS + 1):
            if result.get("all_green"):
                break
            self.claude(feedback(result), "fix", resume=True)
            result = self.grade_round(n)

    # ---------- export ----------

    def leaks(self) -> list[str]:
        found = set()
        for line in self.raw.read_text(encoding="utf-8").splitlines():
            try:
                e = json.loads(line)
            except json.JSONDecodeError:
                continue
            if e.get("type") not in ("assistant", "user"):
                continue
            for c in e.get("message", {}).get("content", []) if isinstance(e.get("message", {}).get("content"), list) else []:
                if c.get("type") in ("tool_use", "tool_result"):
                    blob = json.dumps(c, ensure_ascii=False)
                    found |= {pat for pat in LEAK_PATTERNS if pat in blob}
        return sorted(found)

    def finish(self, wall: float) -> None:
        final = self.rounds[-1]
        loaded = loaded_context(self.raw)
        record = {
            "name": self.name, "condition": self.condition, "model": MODEL, "finished": now(),
            "claude_code": claude_version(), "skills_sha": SKILLS_SHA if self.condition == "skills" else None,
            "wall_s": round(wall, 1), "loaded": loaded, "leaks": self.leaks(),
            "first_round": summarize_round(self.rounds[0]),
            "rounds": [summarize_round(r) for r in self.rounds],
            "fix_rounds_used": len(self.rounds) - 1,
            "green_at_round": next((r["round"] for r in self.rounds if r.get("all_green")), None),
            "disclosed": sorted({i for d in self.dialogue for i in d["disclosed"]}),
            "questions_asked": sum(len(d["questions"]) for d in self.dialogue),
            "calls": self.calls,
        }
        (self.dir / "record.json").write_text(json.dumps(record, ensure_ascii=False, indent=2), encoding="utf-8")
        (self.dir / "dialogue.json").write_text(json.dumps(self.dialogue, ensure_ascii=False, indent=2), encoding="utf-8")
        export(self, record)
        print(f"{self.name}: round0 rules={record['first_round']['rules_passed']}/5 "
              f"green_at={record['green_at_round']} leaks={record['leaks']} "
              f"cost=${sum(c['cost_usd'] or 0 for c in self.calls):.2f} wall={wall/60:.1f}min")


ANSWERS = po.load_answers()


def summarize_round(r: dict) -> dict:
    if r.get("category") != "graded":
        return {"round": r.get("round"), "category": r.get("category"), "rules": {}, "rules_passed": 0,
                "all_green": False}
    return {"round": r["round"], "category": "graded", "rules": r["rules"], "rules_passed": r["rules_passed"],
            "all_green": r["all_green"], "regression_failed": r["regression"].get("failed", []),
            "own_tests": {k: v for k, v in r["own_tests"].items() if k != "log"}}


def feedback(result: dict) -> str:
    lines = ["The acceptance check failed. You cannot see the acceptance tests; here is what failed.", ""]
    if result.get("category") == "build_failed":
        lines += ["The API project does not build:", "```", result.get("build_log", "")[-3000:], "```"]
    elif result.get("category") == "grader_error":
        lines += ["The acceptance tests could not run against your code (the public API may have changed):",
                  "```", (result.get("acceptance_log") or result.get("error", ""))[-3000:], "```"]
    else:
        for t in result["acceptance"]:
            if t["outcome"] != "Passed":
                lines.append(f"- {t['name']}: {t['message']}")
        for name in result["regression"].get("failed", []):
            lines.append(f"- existing test {name} now fails")
    lines += ["", "Fix the implementation, make sure the build and your tests pass, and commit."]
    return "\n".join(lines)


def find_spec(ws: Path) -> Path | None:
    specs = sorted((ws / ".scratch").glob("**/spec.md")) if (ws / ".scratch").exists() else []
    return specs[-1] if specs else None


def loaded_context(raw: Path) -> dict:
    """What each session actually loaded: skills, plugins, MCP servers, memory path (first init event)."""
    for line in raw.read_text(encoding="utf-8").splitlines():
        try:
            e = json.loads(line)
        except json.JSONDecodeError:
            continue
        if e.get("type") == "system" and e.get("subtype") == "init":
            return {"model": e.get("model"), "skills": e.get("skills"), "plugins": e.get("plugins"),
                    "mcp_servers": e.get("mcp_servers"), "permission_mode": e.get("permissionMode"),
                    "claude_code": e.get("claude_code_version")}
    return {}


def claude_version() -> str:
    return subprocess.run(["claude", "--version"], capture_output=True, text=True).stdout.strip()


def ensure_skills() -> None:
    if not (MP_SKILLS / ".git").exists():
        subprocess.run(["git", "clone", "-q", SKILLS_REPO, str(MP_SKILLS)], check=True)
    subprocess.run(["git", "-c", "advice.detachedHead=false", "checkout", "-q", SKILLS_SHA], cwd=MP_SKILLS, check=True)


def install_skills(ws: Path) -> None:
    """Project-level install of the pinned skills + the files /setup-matt-pocock-skills would write
    (local markdown issue tracker, single-context domain docs, no triage)."""
    ensure_skills()
    src = MP_SKILLS / "skills"
    for s in SKILLS:
        shutil.copytree(src / s, ws / ".claude" / "skills" / Path(s).name)
    setup = src / "engineering" / "setup-matt-pocock-skills"
    (ws / "docs" / "agents").mkdir(parents=True, exist_ok=True)
    shutil.copy2(setup / "issue-tracker-local.md", ws / "docs" / "agents" / "issue-tracker.md")
    shutil.copy2(setup / "domain.md", ws / "docs" / "agents" / "domain.md")
    (ws / "CLAUDE.md").write_text(
        "## Agent skills\n\n### Issue tracker\n\nIssues and specs are local markdown files under `.scratch/`. "
        "See `docs/agents/issue-tracker.md`.\n\n### Domain docs\n\nSingle-context: `GLOSSARY.md` and `docs/adr/` "
        "at the repo root. See `docs/agents/domain.md`.\n", encoding="utf-8")


# ---------- sanitize + export to out/runs ----------

def sanitize(text: str) -> str:
    for path, label in ((WORK, "<WORK>"), (Path.home(), "~"), (REPO, "<REPO>")):
        for variant in {str(path), str(path).replace("\\", "/"), str(path).replace("\\", "\\\\")}:
            text = text.replace(variant, label)
    text = re.sub(r"(?i)\b[cd]:[\\/]+users[\\/]+[^\\/\s\"']+", "~", text)
    return text


def export(trial: Trial, record: dict) -> None:
    if trial.name.startswith("pilot-"):
        dest = WORK / "pilot-export" / trial.name  # pilots are not part of the results
    else:
        dest = OUT / "runs" / trial.name
    if dest.exists():
        shutil.rmtree(dest)
    dest.mkdir(parents=True)
    usage = {k: v for k, v in record.items() if k not in ("rounds", "first_round")}
    (dest / "usage.json").write_text(sanitize(json.dumps(usage, ensure_ascii=False, indent=2)), encoding="utf-8")
    grades = {"first_round": record["first_round"], "rounds": record["rounds"],
              "green_at_round": record["green_at_round"], "fix_rounds_used": record["fix_rounds_used"]}
    (dest / "grade.json").write_text(json.dumps(grades, ensure_ascii=False, indent=2), encoding="utf-8")
    for p in sorted(trial.dir.glob("*.patch")):
        (dest / p.name).write_text(sanitize(p.read_text(encoding="utf-8")), encoding="utf-8")
    md = [f"# {trial.name} ({trial.condition})", ""]
    for i, d in enumerate(trial.dialogue, 1):
        md += [f"## Round {i}: agent", "", d["agent"], ""]
        if d["po"]:
            md += [f"## Round {i}: product owner (rules disclosed: {', '.join(d['disclosed']) or 'none'})", "", d["po"], ""]
    md += ["## Calls", "", "| stage | turns | cost (USD, est.) | wall s |", "|---|---|---|---|"]
    md += [f"| {c['stage']} | {c['num_turns']} | {c['cost_usd']} | {c['wall_s']} |" for c in trial.calls]
    (dest / "transcript.md").write_text(sanitize("\n".join(md)) + "\n", encoding="utf-8")


# ---------- schedule ----------

def schedule() -> list[dict]:
    rng = random.Random(SEED)
    plan = []
    for block in range(1, BLOCKS + 1):
        order = CONDITIONS[:]
        rng.shuffle(order)
        plan += [{"block": block, "condition": c, "name": f"{c}-{block:02d}"} for c in order]
    return plan


def note(line: str) -> None:
    path = OUT / "notes.md"
    if not path.exists():
        path.write_text("# Run notes\n\nInfrastructure problems during the trials and what was done about them.\n\n", encoding="utf-8")
    with path.open("a", encoding="utf-8") as f:
        f.write(f"- {line}\n")


def spent_so_far() -> float:
    total = 0.0
    for usage in (OUT / "runs").glob("*/usage.json"):
        total += sum(c.get("cost_usd") or 0 for c in json.loads(usage.read_text(encoding="utf-8"))["calls"])
    return total


def write_config() -> None:
    """Freeze what the trials ran with."""
    dotnet = subprocess.run(["dotnet", "--version"], cwd=grade.STARTER, capture_output=True, text=True).stdout.strip()
    config = {
        "model": MODEL, "claude_code": claude_version(), "dotnet_sdk": dotnet, "skills_sha": SKILLS_SHA,
        "skills": SKILLS, "turns": TURNS, "max_clarify_rounds": MAX_CLARIFY_ROUNDS,
        "max_fix_rounds": MAX_FIX_ROUNDS, "max_nudges": MAX_NUDGES, "call_timeout_s": CALL_TIMEOUT,
        "disallowed_tools": DISALLOWED, "permission_mode": "bypassPermissions", "seed": SEED,
        "repo_commit": subprocess.run(["git", "rev-parse", "HEAD"], cwd=REPO, capture_output=True, text=True).stdout.strip(),
    }
    (OUT / "config.json").write_text(json.dumps(config, indent=2), encoding="utf-8")


def main() -> int:
    if not sys.argv[1:]:
        print(__doc__)
        return 2
    if REPO in WORK.parents or WORK == REPO:
        sys.exit(f"WORK_DIR {WORK} is inside the repository; the agent could find the hidden tests.")
    cmd = sys.argv[1]
    if cmd == "schedule":
        OUT.mkdir(exist_ok=True)
        (OUT / "schedule.json").write_text(json.dumps(schedule(), indent=2), encoding="utf-8")
        print(f"wrote {len(schedule())} trials to out/schedule.json")
    elif cmd == "one":
        condition, name = sys.argv[2], sys.argv[3]
        assert condition in CONDITIONS, condition
        Trial(condition, name).run()
    elif cmd == "all":
        # Optional: --blocks N (only blocks 1..N), --budget USD (stop before a trial once spent >= budget).
        args = sys.argv[2:]
        max_block = int(args[args.index("--blocks") + 1]) if "--blocks" in args else BLOCKS
        budget = float(args[args.index("--budget") + 1]) if "--budget" in args else float("inf")
        write_config()
        api_down = False
        for t in json.loads((OUT / "schedule.json").read_text(encoding="utf-8")):
            if t["block"] > max_block or (OUT / "runs" / t["name"] / "grade.json").exists():
                continue
            spent = spent_so_far()
            if spent >= budget:
                print(f"budget reached: ${spent:.2f} >= ${budget:.2f}; stopping before {t['name']}")
                break
            # Infrastructure errors (crash in the driver, product owner or grader) are retried once from a
            # fresh copy; the failed attempt is kept under WORK_DIR/failed/ and logged in out/notes.md.
            if api_down:
                break
            for attempt in range(2):
                try:
                    Trial(t["condition"], t["name"]).run()
                    break
                except Exception as e:  # noqa: BLE001
                    failed = WORK / "failed" / f"{t['name']}-attempt{attempt}"
                    if failed.exists():
                        shutil.rmtree(failed)
                    if (WORK / "runs" / t["name"]).exists():
                        shutil.move(str(WORK / "runs" / t["name"]), str(failed))
                    note(f"{now()} {t['name']} attempt {attempt}: infrastructure error {e!r}; "
                         f"{'retrying from a fresh copy' if attempt == 0 else 'giving up'}")
                    print(f"{t['name']}: infrastructure error {e!r}", flush=True)
                    if attempt == 1 and isinstance(e, ApiError):
                        # The model is unreachable (logged out, usage limit, outage): stop instead of
                        # burning the rest of the schedule; rerun `all` once it is back.
                        note(f"{now()} stopping: API unavailable ({e})")
                        api_down = True
        print(f"done; spent ${spent_so_far():.2f} on scheduled trials")
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
