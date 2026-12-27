"""BIM-15. Optional round-trip with an independent IFC author and EXPRESS checker."""
import json
import math
from pathlib import Path
import subprocess
import sys
import tempfile

import ifcopenshell
import numpy as np
from ifcopenshell.api import aggregate, context, geometry, project, root, spatial, unit
from ifcopenshell.validate import json_logger, validate


def check_model(model):
    log = json_logger()
    validate(model, log, express_rules=True)
    assert not log.statements, log.statements[:3]


def check_building(folder, cli):
    check_model(ifcopenshell.open(str(Path(__file__).parent / "cases" / "rooms.ifc")))
    model = project.create_file(version="IFC4")

    def item(kind, name):
        return root.create_entity(model, ifc_class=kind, name=name)

    def place(obj, x=0., y=0., z=0.):
        at = np.eye(4)
        at[:3, 3] = [x, y, z]
        geometry.edit_object_placement(model, product=obj, matrix=at)

    def link(parent, child):
        aggregate.assign_object(model, products=[child], relating_object=parent)

    p = item("IfcProject", "Independent synthetic fixture")
    unit.assign_unit(model)
    ctx = context.add_context(model, context_type="Model")
    body = context.add_context(model, context_type="Model", context_identifier="Body",
                               target_view="MODEL_VIEW", parent=ctx)
    site = item("IfcSite", "Site")
    building = item("IfcBuilding", "House")
    link(p, site)
    link(site, building)
    place(site)
    place(building)
    for z in [0., 3.2]:
        level = item("IfcBuildingStorey", f"Floor {z}")
        link(building, level)
        place(level, z=z)
        space = item("IfcSpace", f"Room {z}")
        link(level, space)
        profile = [(0., 0.), (5., 0.), (5., 3.), (2., 3.), (2., 4.), (0., 4.), (0., 0.)]
        rep = geometry.add_slab_representation(model, context=body, depth=2.8, polyline=profile)
        geometry.assign_representation(model, product=space, representation=rep)
        place(space, 23., 19., z)
        wall = item("IfcWall", f"Wall {z}")
        spatial.assign_container(model, products=[wall], relating_structure=level)
        geom = geometry.add_wall_representation(model, context=body, length=5., height=2.8, thickness=.24)
        geometry.assign_representation(model, product=wall, representation=geom)
        place(wall, 23., 18.76, z)

    source = folder / "House.ifc"
    output = folder / "House.lpfg"
    model.write(str(source))
    check_model(ifcopenshell.open(str(source)))
    subprocess.run(["dotnet", cli, "ifc-building", source, output], check=True)
    data = json.loads(output.read_text(encoding="utf-8"))
    upper = data["layout"]["levels"][1]
    assert math.isclose(upper["baseM"], 3.2, abs_tol=1e-8)
    for room in [data["rooms"][0], upper["draft"]["rooms"][0]]:
        assert math.isclose(room["heightM"], 2.8)
        assert math.isclose(sum(b["area"] for b in room["outline"]), 17.)
    walls = [e for e in data["ifcSource"]["elements"] if e["kind"] == "Wall"]
    assert len(walls) == 2 and all(len(w["footprint"]) == 4 for w in walls)
    linked = {link["globalId"] for link in data["ifcSource"]["links"]}
    assert all(wall["globalId"] in linked for wall in walls)
    print("IFC4 import passed, two 17 m² rooms, 2.8 m height, 3.2 m storey offset and both placed walls")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(dir="artifacts") as work:
        check_building(Path(work), Path(sys.argv[1]))
