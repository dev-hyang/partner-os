"""Validate the S1 golden set: every signal labeled once, enums valid, references resolve,
duplicate groups consistent and kept within one split. Exits 1 on any error.

Usage (from repo root): python -I eval/tools/validate_s1.py [scenario_dir]
"""
import json
import pathlib
import sys
from collections import Counter, defaultdict

TYPES = {"feature", "bug", "question", "incident", "chore", "noise"}
URGENCY = {"low", "normal", "high", "critical"}
DIRECTIONS = {"upstream", "downstream"}
SPLITS = {"dev", "holdout"}


def load(path):
    return json.loads(path.read_text(encoding="utf-8"))


def signal_ids(root):
    ids = []
    for f in sorted((root / "sources").glob("*.json")):
        doc = load(f)
        ids += [f"{doc['source']}:{item['id']}" for item in doc["items"]]
    return ids


def check_label(lab, services, contracts, existing, err):
    sid = lab["id"]
    if lab["type"] not in TYPES:
        err(f"{sid}: bad type {lab['type']}")
    if lab["split"] not in SPLITS:
        err(f"{sid}: bad split {lab['split']}")
    if lab["isRequest"]:
        if lab["type"] == "noise":
            err(f"{sid}: request labeled noise")
        if lab["urgency"] not in URGENCY:
            err(f"{sid}: request needs urgency")
        # A needs_human request may leave the service open: too little is said to know it (CR-008).
        if lab["service"] not in services and not (lab.get("needsHuman") and lab["service"] is None):
            err(f"{sid}: unknown service {lab['service']}")
    elif lab["type"] != "noise" or lab["urgency"] or lab["service"] or lab["dupGroup"]:
        err(f"{sid}: non-request must be noise with no urgency/service/dupGroup")
    if not isinstance(lab.get("needsHuman", False), bool):
        err(f"{sid}: needsHuman must be true or false")
    if lab.get("needsHuman") and not lab["isRequest"]:
        err(f"{sid}: only a request can be needs_human")
    link = lab.get("identifierLink")
    if link is not None and not lab["isRequest"]:
        err(f"{sid}: identifierLink needs a request")
    for key in lab["relatedExisting"]:
        if key not in existing:
            err(f"{sid}: unknown existing item {key}")
    for dep in lab["dependencies"]:
        if dep["service"] not in services or dep["service"] == lab["service"]:
            err(f"{sid}: bad dependency service {dep['service']}")
        if dep["direction"] not in DIRECTIONS:
            err(f"{sid}: bad direction {dep['direction']}")
        if dep["contract"] not in contracts:
            err(f"{sid}: contract not in catalog: {dep['contract']}")


def check_groups(labels, err):
    groups = defaultdict(list)
    for lab in labels:
        if lab["dupGroup"]:
            groups[lab["dupGroup"]].append(lab)
    for gid, members in groups.items():
        if len(members) < 2:
            err(f"{gid}: duplicate group needs >= 2 members")
        # Type is per signal: an incident report and the bug ticket for its root cause can be one need (G3).
        for field in ("split", "service"):
            if len({m[field] for m in members}) > 1:
                err(f"{gid}: members disagree on {field}")
    return groups


def main():
    root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else "eval/scenarios/s1")
    catalog = load(root / "catalog.json")
    services = {s["id"] for s in catalog["services"]}
    contracts = {c for s in catalog["services"] for c in s["contracts"]}
    existing = {i["key"] for i in load(root / "existing-items.json")["items"]}
    labels = load(root / "labels.json")["labels"]

    errors = []
    err = errors.append
    ids = signal_ids(root)
    labeled = Counter(lab["id"] for lab in labels)
    for sid in ids:
        if labeled[sid] != 1:
            err(f"{sid}: labeled {labeled[sid]} times (expected 1)")
    for sid in set(labeled) - set(ids):
        err(f"{sid}: label without a source item")
    for lab in labels:
        check_label(lab, services, contracts, existing, err)
    groups = check_groups(labels, err)
    by_id = {lab["id"]: lab for lab in labels}
    for lab in labels:
        other = by_id.get(lab.get("identifierLink") or "")
        if lab.get("identifierLink") and (other is None or other.get("identifierLink") != lab["id"]):
            err(f"{lab['id']}: identifierLink must name a signal that links back")

    split = Counter(lab["split"] for lab in labels)
    print(f"signals={len(ids)} requests={sum(l['isRequest'] for l in labels)} "
          f"noise={sum(not l['isRequest'] for l in labels)} injections={sum(l['injection'] for l in labels)} "
          f"dupGroups={len(groups)} needsHuman={sum(bool(l.get('needsHuman')) for l in labels)} split dev={split['dev']} holdout={split['holdout']} "
          f"({100 * split['holdout'] // max(len(labels), 1)}% holdout)")
    for e in errors:
        print(f"ERROR {e}")
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
