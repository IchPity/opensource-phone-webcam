"""Prints how many tests ran on the emulator and which ones failed. Fails if there are tests, but none of them ran."""
import sys
import xml.etree.ElementTree as xml
from pathlib import Path

android = Path(sys.argv[1])
total = 0
for file in sorted(android.glob("*/build/outputs/androidTest-results/connected/**/TEST-*.xml")):
    for case in xml.parse(file).iter("testcase"):
        total += 1
        for failure in [*case.iter("failure"), *case.iter("error")]:
            print(f"FAILED {case.get('classname').rpartition('.')[2]}.{case.get('name')}")
            print("    " + "\n    ".join((failure.text or "").strip().splitlines()[:12]))
print(f"{total} tests ran on the emulator.")
if total == 0 and any(android.glob("*/src/androidTest/**/*.kt")):
    sys.exit(1)
