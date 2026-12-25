using Autodesk.Revit.DB;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal static class ConstructionReader
{
    static double Metres(double value)=>UnitUtils.ConvertFromInternalUnits(value,UnitTypeId.Meters);
    static double? Positive(double? value,ForgeTypeId unit)=>value is >0 && double.IsFinite(value.Value)
        ? UnitUtils.ConvertFromInternalUnits(value.Value,unit):null;

    internal static ConstructionSource[] Read(Document doc,ModelEnvelope source)
    {
        var items=new List<ConstructionSource>();
        var parts=source.Edges.Select(e=>e.Host).Concat(source.Faces.Select(f=>f.Host))
            .Concat(source.Inserts).OfType<ModelPart>().DistinctBy(p=>p.Id).OrderBy(p=>p.Id,StringComparer.Ordinal);
        foreach(var part in parts)
        {
            var element=doc.GetElement(part.Id);
            var type=doc.GetElement(part.TypeId);
            var layers=new List<ModelLayer>();
            double? u=null;
            OpeningSource? opening=null;
            try
            {
                if(type is HostObjAttributes host && host.GetCompoundStructure() is {} stack)
                {
                    foreach(var layer in stack.GetLayers())
                    {
                        var material=doc.GetElement(layer.MaterialId) as Material;
                        var asset=material==null?null:doc.GetElement(material.ThermalAssetId) as PropertySetElement;
                        layers.Add(new(material?.UniqueId??"",material?.Name??"Nicht zugewiesen",
                            $"{material?.VersionGuid}/{asset?.VersionGuid}",Metres(layer.Width),
                            Positive(asset?.GetThermalAsset()?.ThermalConductivity,UnitTypeId.WattsPerMeterKelvin)));
                    }
                }
                if(element is FamilyInstance fi && fi.Location is LocationPoint location &&
                    element.Category?.Id.Value is (long)BuiltInCategory.OST_Windows or (long)BuiltInCategory.OST_Doors)
                {
                    double? Size(BuiltInParameter key)=>Positive((element.get_Parameter(key)??type?.get_Parameter(key))?.AsDouble(),UnitTypeId.Meters);
                    var sill=element.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
                    opening=new(element.Category.Id.Value==(long)BuiltInCategory.OST_Windows?OpeningKind.Window:OpeningKind.Door,
                        new(Metres(location.Point.X),-Metres(location.Point.Y)),Size(BuiltInParameter.FAMILY_WIDTH_PARAM),
                        Size(BuiltInParameter.FAMILY_HEIGHT_PARAM),sill?.HasValue==true?Metres(sill.AsDouble()):null);
                }
                double? raw=type switch
                {
                    Autodesk.Revit.DB.WallType wall=>wall.ThermalProperties?.ThermalTransmittance,
                    FloorType floor=>floor.ThermalProperties?.ThermalTransmittance,
                    CeilingType ceiling=>ceiling.ThermalProperties?.ThermalTransmittance,
                    RoofType roof=>roof.ThermalProperties?.ThermalTransmittance,
                    FamilySymbol symbol when symbol.HasThermalProperties()=>symbol.GetThermalProperties()?.ThermalTransmittance,
                    _=>null
                };
                u=Positive(raw,UnitTypeId.WattsPerSquareMeterKelvin);
            }
            catch(Autodesk.Revit.Exceptions.InvalidOperationException){layers.Clear();}
            items.Add(new(part.Id,part.TypeId,part.Name,u,[..layers],opening));
        }
        return [..items];
    }
}
