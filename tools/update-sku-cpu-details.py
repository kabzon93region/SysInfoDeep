"""Merge tools/data/cpu-details.json into data/sku/sku.json.

The SKU database is hand formatted (arrays on one line), so a full JSON round trip would
reflow the whole file. This script only inserts two lines per signature:
  "details": { ... family facts ... },
  "skus": [ ... known models ... ],
It is idempotent: existing details/skus lines inside cpuSignatures are removed first.
"""

import argparse
import hashlib
import json
import os
import re
import sys
import tempfile
from datetime import datetime

LOG_PATH = os.path.join(tempfile.gettempdir(), "skudetails-%s.log" % datetime.now().strftime("%Y%m%d-%H%M%S"))
STARTED = datetime.now()


def log(level, message):
    line = "[%s] %-5s %s" % (datetime.now().strftime("%H:%M:%S"), level, message)
    print(line)
    with open(LOG_PATH, "a", encoding="utf-8") as handle:
        handle.write(line + "\n")


def render_details(item):
    parts = []
    if item.get("codename"):
        parts.append('"codename": ' + json.dumps(item["codename"], ensure_ascii=False))
    if item.get("year"):
        parts.append('"year": %d' % int(item["year"]))
    if item.get("graphics"):
        parts.append('"graphics": ' + json.dumps(item["graphics"], ensure_ascii=False))
    if item.get("memory"):
        parts.append('"memory": ' + json.dumps(item["memory"], ensure_ascii=False))
    if item.get("tdp"):
        parts.append('"tdp": ' + json.dumps(item["tdp"], ensure_ascii=False))
    return '      "details": { ' + ", ".join(parts) + ' },'


def render_skus(item):
    rendered = []
    for sku in item.get("skus", []):
        rendered.append('{ "name": %s, "cores": %d, "threads": %d, "baseMhz": %d }' % (
            json.dumps(sku["name"], ensure_ascii=False),
            int(sku["cores"]),
            int(sku["threads"]),
            int(sku["baseMhz"]),
        ))
    return '      "skus": [' + ", ".join(rendered) + '],'


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sku", default="data/sku/sku.json", help="SKU database to update")
    parser.add_argument("--details", default="tools/data/cpu-details.json", help="family facts source")
    args = parser.parse_args()

    log("INFO", "start: sku=%s details=%s log=%s" % (os.path.abspath(args.sku), os.path.abspath(args.details), LOG_PATH))

    log("INFO", "== stage 1/6: read inputs ==")
    with open(args.sku, "r", encoding="utf-8", newline="") as handle:
        original = handle.read()
    with open(args.details, "r", encoding="utf-8") as handle:
        catalog = json.load(handle)
    families = catalog.get("families", [])
    log("INFO", "families in catalog: %d, sku.json bytes: %d" % (len(families), len(original)))

    log("INFO", "== stage 2/6: locate signatures ==")
    lines = original.split("\n")
    start = next((i for i, line in enumerate(lines) if '"cpuSignatures"' in line), None)
    end = next((i for i, line in enumerate(lines) if '"cpuClaims"' in line), None)
    if start is None or end is None or end <= start:
        log("ERROR", "cannot find cpuSignatures block (start=%s end=%s)" % (start, end))
        return 2
    log("INFO", "signatures block: lines %d..%d" % (start, end))

    name_lines = {}
    drop = set()
    current = {}
    for index in range(start, end):
        line = lines[index]
        stripped = line.strip()
        if stripped.startswith('"details": {') or stripped.startswith('"skus": ['):
            drop.add(index)
            continue
        match = re.match(r'^"vendor":\s*"([^"]+)"', stripped)
        if match:
            current = {"vendor": match.group(1)}
            continue
        match = re.match(r'^"family":\s*(\d+)', stripped)
        if match:
            current["family"] = int(match.group(1))
            continue
        match = re.match(r'^"model":\s*(\d+)', stripped)
        if match:
            current["model"] = int(match.group(1))
            continue
        if stripped.startswith('"name":') and "vendor" in current and "family" in current and "model" in current:
            key = (current["vendor"], current["family"], current["model"])
            name_lines[key] = index

    log("INFO", "signatures found: %d, stale details/skus lines: %d" % (len(name_lines), len(drop)))

    log("INFO", "== stage 3/6: match catalog to signatures ==")
    inserts = {}
    unmatched = []
    for item in families:
        key = (item["vendor"], int(item["family"]), int(item["model"]))
        if key not in name_lines:
            unmatched.append(key)
            continue
        block = []
        details_line = render_details(item)
        if details_line != '      "details": {  },':
            block.append(details_line)
        if item.get("skus"):
            block.append(render_skus(item))
        if block:
            inserts[key] = (name_lines[key], block)

    for key in unmatched:
        log("WARN", "catalog family not in sku.json: %s %s/%s" % key)
    log("INFO", "signatures to update: %d, unmatched: %d" % (len(inserts), len(unmatched)))

    log("INFO", "== stage 4/6: rebuild text ==")
    insert_at = {name_index: block for name_index, block in inserts.values()}
    output = []
    updated = 0
    for index, line in enumerate(lines):
        if index in drop:
            continue
        output.append(line)
        if index in insert_at:
            output.extend(insert_at[index])
            updated += 1

    text = "\n".join(output)
    text = re.sub(r'"version":\s*\d+,', '"version": 4,', text, count=1)
    text = re.sub(r'"updated":\s*"[^"]*",', '"updated": "%s",' % catalog.get("updated", "2026-12-07"), text, count=1)

    log("INFO", "== stage 5/6: validate ==")
    try:
        parsed = json.loads(text)
    except ValueError as error:
        log("ERROR", "result is not valid JSON: %s" % error)
        return 3

    signatures = parsed.get("cpuSignatures", [])
    with_details = sum(1 for item in signatures if item.get("details"))
    with_skus = sum(1 for item in signatures if item.get("skus"))
    total_skus = sum(len(item.get("skus", [])) for item in signatures)
    log("INFO", "parsed ok: signatures=%d details=%d skus-blocks=%d skus=%d" % (
        len(signatures), with_details, with_skus, total_skus))

    if len(signatures) != len(name_lines):
        log("ERROR", "signature count changed: %d -> %d" % (len(name_lines), len(signatures)))
        return 4

    log("INFO", "== stage 6/6: write ==")
    with open(args.sku, "w", encoding="utf-8", newline="") as handle:
        handle.write(text)

    digest = hashlib.sha256(text.encode("utf-8")).hexdigest()
    log("INFO", "done: updated=%d bytes=%d sha256=%s log=%s" % (
        updated, len(text.encode("utf-8")), digest, LOG_PATH))
    log("INFO", "elapsed: %.1fs" % (datetime.now() - STARTED).total_seconds())
    return 0


if __name__ == "__main__":
    sys.exit(main())
