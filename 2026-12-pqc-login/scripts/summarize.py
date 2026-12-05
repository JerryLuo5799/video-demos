"""Parse out/runs/*, assert the expected results, write out/summary.md, out/summary.csv and out/excerpts/.

Exit code 1 if any expectation fails. Generated files only; do not edit them by hand.
"""
import csv
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
RUNS = ROOT / "out" / "runs"
EXC = ROOT / "out" / "excerpts"
rows: list[dict] = []
failures: list[str] = []


def read(rel: str) -> str:
    return (RUNS / rel).read_text(encoding="utf-8", errors="replace")


def record(check: str, value, expected=None):
    ok = expected is None or value == expected
    rows.append({"check": check, "value": value, "expected": "" if expected is None else expected, "ok": ok})
    if not ok:
        failures.append(f"{check}: got {value!r}, expected {expected!r}")


def grab(pattern: str, text: str, default="(missing)"):
    m = re.search(pattern, text, re.M)
    return m.group(1).strip() if m else default


# 1. Which OpenSSL each side uses (nginx: the library it runs with, from nginx -V)
v = read("preflight-01/versions.txt")
sections = dict(re.findall(r"^## (\S+)\n(.*?)(?=^## |\Z)", v, re.M | re.S))


def runtime_openssl(text):
    return grab(r"running with OpenSSL (\d+\.\d+\.\d+)", text, None) or grab(r"OpenSSL (\d+\.\d+\.\d+)", text)


versions = {"client": grab(r"^OpenSSL (\d+\.\d+\.\d+)", sections.get("client", "")),
            "tls-old": runtime_openssl(sections.get("tls-old", "")),
            "tls-new": runtime_openssl(sections.get("tls-new", ""))}
for name, ver in versions.items():
    record(f"openssl {name}", ver)


def ver_tuple(x):
    return tuple(int(n) for n in x.split(".")[:2]) if re.match(r"^\d+\.\d+", x) else (0, 0)


record("openssl tls-old is 3.0.x", ver_tuple(versions["tls-old"]) == (3, 0), True)
record("openssl tls-new >= 3.5", ver_tuple(versions["tls-new"]) >= (3, 5), True)
record("openssl client >= 3.5", ver_tuple(versions["client"]) >= (3, 5), True)


# 2. Negotiated group, same client defaults
def handshake(name):
    t = read(f"handshake-{name}-01/s_client.txt")
    group = grab(r"^Negotiated TLS1\.3 group: (\S+)", t, None) or grab(r"^Peer Temp Key: (\w+)", t)
    return t, {
        "protocol": grab(r"^Protocol: (\S+)", t),
        "group": group,
        "signature": grab(r"^Peer signature type: (\S+)", t),
        "clienthello": int(grab(r">>> .*Handshake \[length ([0-9a-f]+)\], ClientHello", t, "0"), 16),
        "serverhello": int(grab(r"<<< .*Handshake \[length ([0-9a-f]+)\], ServerHello", t, "0"), 16),
    }


old_t, old = handshake("old")
new_t, new = handshake("new")
for name, h, t in (("old", old, old_t), ("new", new, new_t)):
    record(f"handshake {name} protocol", h["protocol"], "TLSv1.3")
    record(f"handshake {name} certificate verified", grab(r"^Verification: (\S+)", t), "OK")
    record(f"handshake {name} server signature (CertificateVerify)", h["signature"], "ecdsa_secp256r1_sha256")
    record(f"handshake {name} serverhello bytes > 0", h["serverhello"] > 0, True)
    record(f"handshake {name} serverhello bytes", h["serverhello"])
record("handshake old group", old["group"], "X25519")
record("handshake new group", new["group"], "X25519MLKEM768")

# 3. ClientHello size by offered groups (same server)
sizes = {}
for name in ("x25519-only", "hybrid-only", "default"):
    t = read(f"clienthello-{name}-01/s_client.txt")
    sizes[name] = int(grab(r">>> .*Handshake \[length ([0-9a-f]+)\], ClientHello", t, "0"), 16)
    record(f"clienthello {name} bytes", sizes[name])
    record(f"clienthello {name} measured", sizes[name] > 0, True)
record("clienthello default > 1460 (one typical TCP segment)", sizes["default"] > 1460, True)

# 4. Login flow
log = read("login-flow-01/log.txt")
codes = re.findall(r"^\S.*-> HTTP (\d+)", log, re.M)
me = re.findall(r"/me -> HTTP (\d+)", log)
accounts = [json.loads(m) for m in re.findall(r"account: (\{.*\})", log)]
record("login/logout codes", " ".join(codes), "401 200 200 200")
record("/me after each step (wrong, right, logout, right)", " ".join(me), "401 200 401 200")
record("account algorithms", " / ".join(a["algorithm"].split(" ")[0] for a in accounts), "pbkdf2 / pbkdf2 / argon2id / argon2id")
record("account versions", " ".join(str(a["version"]) for a in accounts), "1 1 2 2")
record("legacy hash detail", accounts[0]["algorithm"] if accounts else "(missing)")
record("new hash detail", accounts[-1]["algorithm"] if accounts else "(missing)")

# 5. ML-KEM
for env in ("linux", "host"):
    p = RUNS / f"mlkem-{env}-01/output.txt"
    t = p.read_text(encoding="utf-8") if p.exists() else ""
    expected = (lambda x: x) if env == "linux" else (lambda x: None)
    record(f"mlkem {env} runtime", grab(r"^Runtime: (.*)$", t))
    record(f"mlkem {env} supported", grab(r"^MLKem.IsSupported: (\S+)", t), expected("True"))
    record(f"mlkem {env} public key bytes", grab(r"^public key.*?: (\d+)", t), expected("1184"))
    record(f"mlkem {env} ciphertext bytes", grab(r"^ciphertext:\s+(\d+)", t), expected("1088"))
    record(f"mlkem {env} shared secret bytes", grab(r"^shared secret:\s+(\d+)", t), expected("32"))
    record(f"mlkem {env} same secret", grab(r"^both sides got the same secret: (\S+)", t), expected("True"))

# 6. Unit tests
record("unit tests", read("tests-01/result.txt").strip().splitlines()[0] if read("tests-01/result.txt").strip() else "(missing)")
record("unit tests failed", grab(r"Failed:\s+(\d+)", read("tests-01/result.txt")), "0")

# ---- excerpts used on screen (short, real lines only)
EXC.mkdir(parents=True, exist_ok=True)


def lines(text, pattern):
    return "\n".join(l for l in text.splitlines() if re.match(pattern, l))


hs = r"^(Protocol:|Negotiated TLS1\.3 group:|Peer Temp Key:|Peer signature type:)"
(EXC / "handshake-old.txt").write_text("$ openssl s_client -connect localhost:8441\n" + lines(old_t, hs) + "\n", encoding="utf-8")
(EXC / "handshake-new.txt").write_text("$ openssl s_client -connect localhost:8442\n" + lines(new_t, hs) + "\n", encoding="utf-8")
(EXC / "login-flow.txt").write_text(log, encoding="utf-8")
(EXC / "mlkem.txt").write_text((RUNS / "mlkem-linux-01/output.txt").read_text(encoding="utf-8"), encoding="utf-8")
(EXC / "clienthello.txt").write_text("\n".join(f"{k}: {v} bytes" for k, v in sizes.items()) + "\n", encoding="utf-8")

# ---- summary files
with open(ROOT / "out" / "summary.csv", "w", newline="", encoding="utf-8") as f:
    w = csv.DictWriter(f, fieldnames=["check", "value", "expected", "ok"])
    w.writeheader()
    w.writerows(rows)

md = ["# Summary (generated by scripts/summarize.py)", "",
      "| check | value | expected | ok |", "|---|---|---|---|"]
esc = lambda x: str(x).replace("|", "\\|")
md += [f"| {esc(r['check'])} | {esc(r['value'])} | {esc(r['expected'])} | {'yes' if r['ok'] else '**NO**'} |" for r in rows]
md += ["", "All expectations met." if not failures else "FAILED:\n" + "\n".join(f"- {x}" for x in failures), ""]
(ROOT / "out" / "summary.md").write_text("\n".join(md), encoding="utf-8")

print("\n".join(md))
sys.exit(1 if failures else 0)
