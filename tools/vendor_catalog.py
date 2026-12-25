"""Build the local, non-distributable product index from pinned manufacturer archives."""
import argparse
import collections
import csv
import gzip
import hashlib
import io
import json
from pathlib import Path
import re
import urllib.request
import zipfile

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / "artifacts" / "catalog"
RAW = OUT / "raw"


def encode(value):
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode("utf-8")


def archive(record, fetch):
    path = RAW / record["name"]
    if not path.exists() and fetch:
        with urllib.request.urlopen(record["url"], timeout=90) as response:
            data = response.read(64 * 1024 * 1024 + 1)
        if hashlib.sha256(data).hexdigest() != record["sha256"]:
            raise ValueError(f"{path.name}: changed source. Review the new release before importing.")
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != record["sha256"]:
        raise ValueError(f"{path.name}: original archive digest mismatch")
    return zipfile.ZipFile(path)


def panels(rows, brand, digest, version):
    """VDI 3805/6: only single-curve, length-rated passive panel families. No vendor code execution."""
    group = series = block = None
    for line, row in enumerate(rows + [["100"]], 1):
        tag = row[0]
        if tag in ("100", "110", "700"):
            if block and group == "1" and block[7] == "M" and len(curves) == 1:
                family = series[3]
                if (brand == "KERMI" and family.startswith("therm-x2 ")) or (
                        brand == "Purmo" and "Compact" in family):
                    watts, exponent = map(float, curves[0][2:4])
                    height, depth = map(int, block[3:5])
                    if not min(height, depth, watts, exponent) > 0:
                        raise ValueError("Non-positive dimensions or thermal data")
                    for width in widths:
                        if width <= 0:
                            raise ValueError("Non-positive length")
                        # RAD-001: normalize the reference output per linear metre only.
                        key = f"{brand}-{version}-{group}-{series[1]}-{block[1]}-{width}"
                        yield dict(id=key, brand=brand, series=family, variant=block[5],
                                   widthM=width/1000, heightM=height/1000, depthM=depth/1000,
                                   ratedWatts=round(watts*width/1000, 6), ratedExcessK=50,
                                   exponent=exponent, minimumExcessK=None, maximumExcessK=None,
                                   resistancePaS2M6=None, sourceSha256=digest, sourceLine=start,
                                   revision=version)
            block = None
            if tag == "100" and len(row)>1:
                group = row[1]
            elif tag == "110":
                series = row
            elif tag == "700":
                block, start, widths, curves = row, line, [], []
        elif tag == "710.01" and block and block[7]=="M":
            widths.append(int(row[2]))
        elif tag == "710.02" and block:
            curves.append(row)


def normalize(fetch):
    RAW.mkdir(exist_ok=True, parents=True)
    papers, products = [], []
    for source in json.loads((HERE / "catalog-sources.json").read_text(encoding="utf-8")):
        with archive(source, fetch) as z:
            for info in z.infolist():
                name = info.filename
                if not re.search(r"(?i)\.(vdi|csv|001|wrg|rab)$",name):
                    continue
                ext = name.rsplit(".",1)[-1].lower()
                fmt = {"vdi":"VDI3805","csv":"ETIM"}.get(ext,"DATANORM")
                target = f"records-{len(papers)+1:02}.jsonl.gz"
                item = dict(archive=source["name"],member=name,format=fmt,file=target,brand=source["brand"])
                digest = hashlib.sha256(z.read(info)).hexdigest()
                item["sha256"] = digest
                encoding = "cp850" if fmt == "DATANORM" else "cp1252"
                with z.open(info) as raw, io.TextIOWrapper(raw,encoding=encoding,errors="replace") as text:
                    if fmt == "VDI3805":
                        rows = [s.rstrip("\r\n").split(";") for s in text]
                        if rows[0][0] != "010":
                            raise ValueError(name)
                        part, edition, version = rows[0][1], rows[0][2], rows[0][4]
                        item.update(part=part,edition=edition,revision=version)
                        if part=="6" and edition=="202201":
                            found = list(panels(rows,source["brand"],digest,version))
                            item["indexedPanels"] = len(found)
                            products.extend(found)
                    else:
                        rows = csv.reader(text, delimiter=";",quoting=csv.QUOTE_NONE if fmt=="DATANORM" else csv.QUOTE_MINIMAL)
                    with gzip.GzipFile(OUT/target,mode="wb",mtime=0,compresslevel=3) as handle:
                        count = 0
                        for count,fields in enumerate(rows,1):
                            handle.write(encode(dict(row=count,fields=fields))+b"\n")
                        item["recordCount"] = count
                papers.append(item)
    keys = collections.Counter(x["id"] for x in products)
    if len(keys)!=len(products) or not products:
        raise ValueError("Empty catalog or duplicate IDs")
    blob = encode(dict(schemaVersion=1,products=products))
    temp = OUT / "panels.tmp"
    temp.write_bytes(gzip.compress(blob,compresslevel=7,mtime=0))
    temp.replace(OUT / "panels.json.gz")
    (OUT / "index.json").write_text(json.dumps(dict(schemaVersion=1,documents=papers),
        ensure_ascii=False,indent=2)+"\n",encoding="utf-8")
    print(len(papers),"documents",sum(x["recordCount"] for x in papers),"rows",
          collections.Counter(p["brand"] for p in products))


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("--fetch",action="store_true",help="Fetch missing original archives from the documented suppliers")
    normalize(parser.parse_args().fetch)
    from audit_panels import audit
    audit()
