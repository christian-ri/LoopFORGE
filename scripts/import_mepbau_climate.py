"""Convert the published CC BY climate modules to exact-postcode TSV.

Pass a directory containing the ten pinned JavaScript modules. The script
extracts JSON string literals as data and executes no JavaScript.
"""
import hashlib
import json
import re
import sys
from pathlib import Path

MODULES = (
    "f7ae38d8499758ab", "4dd462c5a1558edc", "ee45804a73b0513e",
    "b7376ed9b29d8ee7", "e98e35b71601f3cf", "e76d58839ea57797",
    "382fd961dac2a356", "06b7ca68a75652b5", "a5bec2ce9a772db6",
    "0c9bbd69b80db253",
)

source = Path(sys.argv[1])
output = Path(sys.argv[2])
rows = ["postal_code\tdesign_c_tenths\tannual_mean_c_tenths\taltitude_m\tmethod\tlocality"]
hashes = []
for digit, module in enumerate(MODULES):
    data = (source / (module + ".js")).read_bytes()
    hashes.append(hashlib.sha256(data).hexdigest() + "  " + module + ".js")
    match = re.search(r'"ROWS",0,("(?:[^"\\]|\\.)*")', data.decode("utf-8"))
    postal = 0
    place = ""
    for row in json.loads(match[1]).splitlines():
        delta, design, mean, altitude, title, *method = row.split(",")
        delta = int(delta)
        postal += delta
        place = title or place
        assert delta > 0 and postal // 10000 == digit and place and "\t" not in place
        assert -600 <= int(design) <= 800 and -600 <= int(mean) <= 800
        int(altitude)
        assert method in ([], ["s"])
        rows.append(f"{postal:05}\t{design}\t{mean}\t{altitude}\t{'station' if method else 'grid'}\t{place}")
output.write_bytes(("\n".join(rows) + "\n").encode())
output.with_suffix(".sources.sha256").write_text("\n".join(hashes) + "\n")
