#!/usr/bin/env python3
"""Acceptance check on real devices: reads a diagnosis report taken after a switch and says
whether it worked.

    pbpaste | python3 -I tools/hardware-check.py pc     after moving keyboard and mouse to the PC
    pbpaste | python3 -I tools/hardware-check.py mac    after moving them to the Mac

Take the report about a minute after the switch, when the scroll repair on the PC is done.
"""
import re
import sys

ADDRESS = r"[0-9a-f]{2}(?:-[0-9a-f]{2}){5}"


def parts(report):
    pc = report.find("===== MagicBridge PC")
    if pc < 0:
        sys.exit("FAIL  the PC didn't answer: no PC part in the report")
    return report[:pc], report[pc:]


def section(text, start, end="\n--- "):
    begin = text.find(start)
    if begin < 0:
        return ""

    stop = text.find(end, begin + len(start))

    return text[begin:] if stop < 0 else text[begin:stop]


def after_last(lines, marker):
    for i in range(len(lines) - 1, -1, -1):
        if marker in lines[i]:
            return lines[i:]

    return []


def check_pc(mac, pc):
    results = []
    devices = re.findall(r"^  (" + ADDRESS + r") on PC: .* connected=(\w+)", pc, re.M)
    results.append(("the Mac named its devices", bool(devices)))
    for address, connected in devices:
        results.append((address + " is connected to the PC", connected == "True"))

    filters = re.findall(r"^  mouse \S+: filter (\w+)", pc, re.M)
    results.append((
        "a mouse with the scroll filter",
        bool(filters) and all(state == "set" for state in filters),
    ))
    log = section(pc, "--- PC switch.log").splitlines()
    switch = after_last(log, "drop old pairing")
    results.append(("a switch to the PC is in the log", bool(switch)))
    failed = any(re.search(r"pair \w+: result [1-9]", line) for line in switch)
    results.append(("every device paired", bool(switch) and not failed))
    results.append(("the PC confirmed it", any("ok -> " in line for line in switch)))
    results.append((
        "the mouse came back after the scroll repair",
        not any("mouse not back" in line for line in switch),
    ))

    return results


def check_mac(mac, pc):
    results = []
    devices = re.findall(r"^  (" + ADDRESS + r")[^\n]*: connected=(\w+)", mac, re.M)
    results.append(("the Mac lists its devices", bool(devices)))
    for address, connected in devices:
        results.append((address + " is connected to the Mac", connected == "true"))

    grabs = re.findall(
        r"^\S+ \S+ grab (" + ADDRESS + r"): pair (-?\d+)",
        section(mac, "--- Mac log", "\n====="),
        re.M,
    )
    last = {}
    for address, result in grabs:
        last[address] = result

    results.append(("a switch to the Mac is in the log", bool(last)))
    for address, result in last.items():
        results.append((address + " paired without waiting for a time-out", result == "0"))

    return results


def main():
    if len(sys.argv) != 2 or sys.argv[1] not in ("pc", "mac"):
        sys.exit(__doc__)

    mac, pc = parts(sys.stdin.read())
    check = check_pc if sys.argv[1] == "pc" else check_mac
    results = check(mac, pc)
    for name, ok in results:
        print(("ok    " if ok else "FAIL  ") + name)

    sys.exit(0 if all(ok for _, ok in results) else 1)


main()
