"""Optional, not part of run.sh: open both terminators in Microsoft Edge (Playwright) and read the
negotiated group the browser reports over CDP (Network.responseReceived -> securityDetails.keyExchangeGroup).
Start the containers first (DEMO_PASSWORD=x docker compose -f docker/compose.yaml up -d), then:
    python scripts/edge_probe.py out/browser/login-page.png > out/browser/edge-cdp.json
"""
import json, sys
from playwright.sync_api import sync_playwright
out = {}
with sync_playwright() as p:
    b = p.chromium.launch(channel="msedge", args=["--ignore-certificate-errors"])
    for name, port in (("old", 8441), ("new", 8442)):
        ctx = b.new_context(ignore_https_errors=True)
        page = ctx.new_page()
        cdp = ctx.new_cdp_session(page)
        cdp.send("Network.enable")
        got = {}
        cdp.on("Network.responseReceived", lambda e, got=got: got.setdefault("sd", e["response"].get("securityDetails")) if e["type"] == "Document" else None)
        page.goto(f"https://localhost:{port}/")
        sd = got.get("sd") or {}
        out[name] = {k: sd.get(k) for k in ("protocol", "keyExchange", "keyExchangeGroup", "cipher", "certificateId")}
        if name == "new":
            page.screenshot(path=sys.argv[1])
        ctx.close()
    out["browser"] = b.version
    b.close()
print(json.dumps(out, indent=1))
