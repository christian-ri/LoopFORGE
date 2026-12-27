"""Optional external checks. Run with ifcopenshell, pytest, ezdxf and openpyxl."""
import json
import math
import sys
import tempfile
from pathlib import Path
import subprocess
import ezdxf
import ifcopenshell
import ifcopenshell.validate as validation
import openpyxl

root = Path(sys.argv[1])
run = json.loads((root / 'results.json').read_text(encoding='utf-8'))
panel = run['floor']['preview']
dxf = ezdxf.readfile(root / 'panel.dxf')
audit = dxf.audit()
assert dxf.units == 6 and not audit.errors and not audit.fixes
ifc = ifcopenshell.open(str(root / 'panel.ifc'))
log = validation.json_logger()
validation.validate(ifc, log, express_rules=True)
assert not log.statements, log.statements[:3]
dxf_curves = [[tuple(v.dxf.location) for v in curve.vertices] for curve in dxf.modelspace()]
ifc_curves = [[tuple(v.Coordinates) for v in curve.Points] for curve in ifc.by_type('IfcPolyline')]
assert len(ifc_curves) == len(dxf_curves) == 2
for a, b in zip(ifc_curves, dxf_curves):
    assert len(a) == len(b)
    assert max(math.dist(x, y) for x, y in zip(a, b)) < 1e-8
pipe = dxf_curves[1]
length = sum(math.dist(x, y) for x, y in zip(pipe, pipe[1:]))
assert 0 <= panel['lengthM'] - length < 0.01
book = openpyxl.load_workbook(root / 'schedule.xlsx')
actual = list(book['Network'].values)[1:]
expected = run['hydraulic']['result']['links']
assert len(actual) == len(expected)
for row, flow in zip(actual, expected):
    assert row[0] == flow['id'] and row[8] == run['status'] and row[9] == 'NOT_VERIFIED'
    assert math.isclose(row[3], flow['flowM3S'], abs_tol=1e-12)
assert book['Review']['B4'].value == run['designSha256']
print(f'{len(pipe)} vertices, {length:.6f} m, {len(expected)} schedule entries, IFC schema and DXF audit clean')

# Independently create unit-scaled and rotated input. Verify the reader, including placement composition.
if len(sys.argv) > 2:
    def convert(source):
        output = source.with_suffix(source.suffix+'.json')
        subprocess.run(['dotnet', sys.argv[2], 'cad', str(source), str(output)], check=True)
        return json.loads(output.read_text(encoding='utf-8'))

    with tempfile.TemporaryDirectory() as work:
        path = Path(work) / 'external.dxf'
        model = ezdxf.new('R2010', units=4)
        model.modelspace().add_lwpolyline([(0, 0, 1), (2000, 0, 0)], format='xyb')
        model.modelspace().add_line((0, 0, 0), (0, 0, 3000))
        model.saveas(path)
        traces = convert(path)['lines']
        assert math.isclose(traces[0]['lengthM'], math.pi, abs_tol=.001)
        assert abs(traces[1]['points'][1]['z'] - 3) < 1e-8
        path = Path(work) / 'external.ifc'
        ifc.by_type('IfcSIUnit')[0].Prefix = 'MILLI'
        child = ifc.by_type('IfcAnnotation')[0]
        axis = ifc.createIfcAxis2Placement3D(ifc.createIfcCartesianPoint((3000.,4000.,0.)),ifc.createIfcDirection((0.,0.,1.)),
                                            ifc.createIfcDirection((0.,1.,0.)))
        child.ObjectPlacement = ifc.createIfcLocalPlacement(child.ObjectPlacement, axis)
        log = validation.json_logger()
        validation.validate(ifc, log, express_rules=True)
        assert not log.statements, log.statements[:3]
        ifc.write(str(path))
        trace = next(row for row in convert(path)['lines'] if row['id']==child.GlobalId)
        p, q = trace['points'][:2]
        assert math.dist((p['x'],p['y']),(3,4)) < 1e-8
        assert math.dist((q['x'],q['y']),(3,4+run['panel']['widthM']*.001)) < 1e-8
        print('Independent millimetre DXF bulge, elevation and IFC nested rotation passed')
