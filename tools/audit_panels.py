"""Audit local VDI 3805/6 panel rows against the pinned archive and independent supplier attributes."""
import collections
import csv
from decimal import Decimal
import gzip
import hashlib
import io
import json
from pathlib import Path
import zipfile

from catalog_path import catalog_directory

DIR = catalog_directory()


def records():
    sources = json.loads((DIR / "catalog-sources.json").read_text(encoding="utf-8"))
    for entry in sources:
        data = (DIR / "raw" / entry["name"]).read_bytes()
        if hashlib.sha256(data).hexdigest() != entry["sha256"]:
            raise ValueError(entry["name"])
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            for name in archive.namelist():
                if name.lower().endswith(".csv") or name.upper().startswith("PART06_"):
                    content = archive.read(name)
                    yield name, hashlib.sha256(content).hexdigest(), content.decode("cp1252", errors="replace")


def audit():
    etim = collections.defaultdict(dict)
    sources = {}
    for name, digest, text in records():
        if name.lower().endswith(".csv"):
            for row in csv.reader(io.StringIO(text), delimiter=";"):
                if len(row) >= 5 and row[2] == "EC011022" and row[3] in {
                        "EF024605", "EF015667", "EF024606", "EF000040", "EF000049", "EF001438"}:
                    etim[row[0]][row[3]] = row[4]
        else:
            sources[digest] = [row.split(";") for row in text.splitlines()]
    payload = gzip.decompress((DIR / "panels.json.gz").read_bytes())
    totals = collections.Counter()
    # Independent RAD-001 check at 55/45/20 against ETIM EF015667.
    profiles = json.loads((DIR / "panel-grids.json").read_bytes(), parse_float=Decimal)
    profile, = (g for g in profiles if g["status"] == "match")
    ratio = (Decimal(10)/(Decimal(35)/25).ln()) / profile["referenceK"]
    results = []
    for panel in json.loads(payload)["products"]:
        rows = sources[panel["sourceSha256"]]
        start = panel["sourceLine"]-1
        block = rows[start]
        series = next(row for row in reversed(rows[:start]) if row[0] == "110")
        records_for_size = []
        for j in range(start+1,len(rows)):
            if rows[j][0] in ("700","110","100"):
                break
            records_for_size.append(rows[j])
        def tags(tag):
            return [r for r in records_for_size if r[0] == tag]
        curve, = tags("710.02")
        mm = [int(round(panel[k+"M"]*1000)) for k in ("width","height","depth")]
        width, = [r for r in tags("710.01") if int(r[2]) == mm[0]]
        if not (block[0] == "700" and block[7] == "M" and block[5] == panel["variant"] and
                rows[0][1:3] == ["6","202201"] and rows[0][4] == panel["revision"] and
                panel["series"] == series[3] and list(map(int,block[3:5])) == mm[1:] and
                all(panel[k+"M"] == m/1000 for k,m in zip(("width","height","depth"),mm)) and
                Decimal(curve[2])*mm[0] == Decimal(str(panel["ratedWatts"]))*1000 and
                panel["ratedExcessK"] == 50 and Decimal(curve[3]) == Decimal(str(panel["exponent"]))):
            raise ValueError(panel["id"])
        status = "VDI"
        article = ""
        if panel["brand"]=="Purmo":
            base = next((r[4] for r in tags("730") if r[3]=="BASE"),"")
            rule = next((r for r in tags("730") if r[3]=="710.01"),None)
            if rule and base:
                token=dict(zip(rule[6::2],rule[7::2])).get(width[1])
                if token:
                    i=int(rule[4])-1
                    article=base[:i]+token+base[i+int(rule[5]):]
            attr=etim.get(article,{})
            if attr:
                def num(key):
                    return Decimal(attr[key].replace(",","."))
                try:
                    status="match"
                    if [num(k) for k in ("EF001438","EF000040","EF000049")]!=mm:
                        status="dimensions"
                    elif abs(num("EF024605")-Decimal(str(panel["ratedWatts"])))>Decimal(".5"):
                        status="rated"
                    elif abs(num("EF024606")-Decimal(curve[3]))>Decimal(".0005"):
                        status="exponent"
                    elif abs(num("EF015667")-Decimal(str(panel["ratedWatts"]))*ratio**Decimal(curve[3]))>Decimal(".5"):
                        status="output"
                except (KeyError,ValueError):
                    status="missing"
        totals[panel["brand"],status]+=1
        results.append([panel["id"],article,status])
    print(totals)
    # Repeated article references cannot identify an unambiguous product.
    counts=collections.Counter(a for _,a,_ in results if a)
    for row in results:
        if row[1] and counts[row[1]]>1:
            row[2]="ambiguous"
    report=dict(schemaVersion=1, indexSha256=hashlib.sha256(payload).hexdigest(),
                rows={key:dict(article=article,status=status) for key,article,status in results})
    encoded=json.dumps(report,sort_keys=True,separators=(",",":")).encode()
    print(collections.Counter(r[2] for r in results))
    print(hashlib.sha256(encoded).hexdigest())
    tmp=DIR / "panel-audit.tmp"
    tmp.write_bytes(encoded)
    tmp.replace(DIR / "panel-audit.json")


if __name__ == "__main__":
    audit()
