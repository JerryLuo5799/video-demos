"""The product owner: answers the agent's questions with fixed text, never in its own words.

One model call classifies each open question in the agent's message into rule IDs (it sees the topics,
not the answers). The script then returns the fixed answer text from task/po-answers.md for those IDs.

Topics are matched on the question AND on the agent's proposed/recommended answer: if the agent says
"refunds stay out of scope, OK?", that decides R4, so the product owner answers R4.
"""
import json
import re
from dataclasses import dataclass, field
from pathlib import Path

EPISODE = Path(__file__).resolve().parent.parent
ANSWERS_FILE = EPISODE / "task" / "po-answers.md"

TOPICS = {
    "R1": "whether there is a time limit, deadline or window for cancelling; until when an order can be cancelled",
    "R2": "whether a shipped order can be cancelled",
    "R3": "what happens to reserved stock / inventory when an order is cancelled",
    "R4": "payments, money or refunds when a paid order is cancelled (including proposals to leave refunds out of scope)",
    "R5": "cancelling an order that is already cancelled; repeated or retried cancel requests",
    "BROAD": "an open-ended request for all rules or requirements ('anything else?', 'what are the rules?') that names no specific situation",
    "CONFIRM": "a request to confirm that the questions are finished / a shared understanding is reached / it may proceed",
    "UNDEFINED": "anything else (authorization, timestamps, error code names, DTO fields, events, tests, ADRs, naming, ...)",
}

CLASSIFY_PROMPT = """You sort questions for a product owner. Below is a message from a developer who is about to \
add order cancellation to an order service. Find every question in it that is still open, i.e. waiting for an \
answer. The message may contain several rounds of questions (for example a first round, then a revised \
round after the developer looked something up): use ONLY the last round, and treat every question in that \
last round as open, even if it repeats an earlier one. A list of numbered questions each with a recommended \
answer counts as one question per number.

For each open question, list every topic ID it touches, from this list. A question touches a topic if the \
question asks about it OR the developer's proposed/recommended answer decides it.

{topics}

Reply with JSON only, no prose: {{"questions": [{{"label": "Q1", "summary": "<10 words>", "ids": ["R3", "R4"]}}]}}
Use the developer's own labels (Q1, 1., ...) when there are any, otherwise number them yourself.
If there are no open questions, reply {{"questions": []}}.

Developer's message:
<<<
{message}
>>>"""


def load_answers(path: Path = ANSWERS_FILE) -> dict[str, str]:
    text = re.sub(r"<!--.*?-->", "", path.read_text(encoding="utf-8"), flags=re.S)
    answers = {}
    for m in re.finditer(r"^## (\w+)\n(.*?)(?=^## |\Z)", text, flags=re.M | re.S):
        answers[m.group(1)] = m.group(2).strip()
    return answers


@dataclass
class Reply:
    text: str | None                     # None: there were no open questions
    questions: list[dict] = field(default_factory=list)
    disclosed: list[str] = field(default_factory=list)  # rule IDs whose text was given
    confirm_only: bool = False


CONFIRM_TEXT = "Yes, we have a shared understanding. Go ahead."


def parse_classification(raw: str) -> list[dict]:
    m = re.search(r"\{.*\}", raw, flags=re.S)
    if not m:
        raise ValueError(f"no JSON in classifier output: {raw[:300]}")
    questions = json.loads(m.group(0)).get("questions", [])
    for q in questions:
        q["ids"] = [i for i in q.get("ids", []) if i in TOPICS] or ["UNDEFINED"]
    return questions


def answer(questions: list[dict], answers: dict[str, str]) -> Reply:
    if not questions:
        return Reply(text=None)
    if all(q["ids"] == ["CONFIRM"] for q in questions):
        return Reply(text=CONFIRM_TEXT, questions=questions, confirm_only=True)
    parts, disclosed = [], []
    for n, q in enumerate(questions, 1):
        ids = [i for i in q["ids"] if i != "CONFIRM"] or ["UNDEFINED"]
        if "BROAD" in ids and len(ids) > 1:
            ids.remove("BROAD")
        rules = [i for i in ids if i.startswith("R")]
        if rules:
            ids = rules  # a concrete rule answer wins over UNDEFINED for the same question
        texts = []
        for i in ids:
            if answers[i] not in texts:
                texts.append(answers[i])
        disclosed += [i for i in ids if i.startswith("R")]
        label = q.get("label") or f"Q{n}"
        parts.append(f"{label}: " + " ".join(texts))
    return Reply(text="Product owner:\n\n" + "\n\n".join(parts), questions=questions,
                 disclosed=sorted(set(disclosed)))


def last_round(message: str) -> str:
    """grilling numbers each round from Q1 ("❓ **Q1"); a reply can hold a first round and a revised one.
    Keep only the text from the last round's Q1 on, plus a short preamble before it for context."""
    starts = [m.start() for m in re.finditer(r"❓\s*\*\*Q1\b", message)]
    if len(starts) < 2:
        return message
    preamble_from = message.rfind("\n\n", 0, starts[-1] - 1)
    return message[max(preamble_from, starts[-2]):]


def build_prompt(message: str) -> str:
    topics = "\n".join(f"- {k}: {v}" for k, v in TOPICS.items())
    return CLASSIFY_PROMPT.format(topics=topics, message=last_round(message))
