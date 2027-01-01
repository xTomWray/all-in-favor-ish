"""Fails unless a Maestro report has exactly the flows of a folder, all passed."""
import pathlib
import re
import sys
import xml.etree.ElementTree as xml

report, folder = map(pathlib.Path, sys.argv[1:])
expected = sorted(re.search(r"^name: (.+)$", flow.read_text(), re.M)[1] for flow in folder.glob("*.yaml"))
if not report.is_file() or not report.read_text().strip():
    sys.exit("Maestro wrote no report.")
cases = xml.parse(report).getroot().findall(".//testcase")
failed = [case.get("name") for case in cases if case.find("failure") is not None or case.find("error") is not None]
ran = sorted(case.get("name") for case in cases)
print(f"{len(ran)} flows, {len(failed)} failed")
if failed:
    sys.exit(f"Failed: {', '.join(failed)}")
if not expected or ran != expected:
    sys.exit(f"Expected {', '.join(expected)} but the report has {', '.join(ran) or 'none'}.")
