using LoopForge.Core;
using Xbim.Ifc;
using Xbim.Ifc4.Interfaces;

namespace LoopForge.Exchange;

public static partial class Ifc
{
    // PHY-003. Qualify only an explicit unambiguous SI declaration. A declared
    // transmittance remains evidence. It does not replace the reviewed assembly.
    static double? DeclaredU(IIfcPropertySingleValue[] values,IIfcDerivedUnit[] defaults)
    {
        if(values.Length!=1 || values[0].NominalValue is not Xbim.Ifc4.MeasureResource.IfcThermalTransmittanceMeasure v ||
            !double.IsFinite(v) || v<=0)return null;
        var unit=values[0].Unit??(defaults.Length==1?defaults[0]:null);
        if(unit is not IIfcDerivedUnit u || u.UnitType!=IfcDerivedUnitEnum.THERMALTRANSMITTANCEUNIT ||
            u.Elements.Count!=3)return null;
        // W/(m² K) = kg s^-3 K^-1. No conversion-based or scaled system inferred.
        var terms=u.Elements.Select(x=>(x.Unit as IIfcSIUnit,(long)x.Exponent)).ToArray();
        bool Term(IfcSIUnitName name,IfcUnitEnum kind,IfcSIPrefix? prefix,long exponent)=>
            terms.Any(t=>t.Item1 is {} s && s.Name==name && s.UnitType==kind && s.Prefix==prefix && t.Item2==exponent);
        return Term(IfcSIUnitName.GRAM,IfcUnitEnum.MASSUNIT,IfcSIPrefix.KILO,1) &&
            Term(IfcSIUnitName.SECOND,IfcUnitEnum.TIMEUNIT,null,-3) &&
            Term(IfcSIUnitName.KELVIN,IfcUnitEnum.THERMODYNAMICTEMPERATUREUNIT,null,-1)?(double)v:null;
    }

    // GEO-002. Preserve ordering in the source layer set, including unnamed air gaps.
    // The occurrence takes precedence over its type. Ambiguous sets are not combined.
    static Func<IIfcProduct,IfcLayerEvidence[]?> Layers(IfcStore model,double unit,List<string> notes)
    {
        var sets=model.Instances.OfType<IIfcRelAssociatesMaterial>()
            .SelectMany(r=>r.RelatedObjects.Select(o=>(o.EntityLabel,r.RelatingMaterial)))
            .ToLookup(x=>x.EntityLabel,x=>x.RelatingMaterial);
        var types=model.Instances.OfType<IIfcRelDefinesByType>()
            .SelectMany(r=>r.RelatedObjects.Select(o=>(o.EntityLabel,Type:r.RelatingType.EntityLabel)))
            .ToLookup(x=>x.EntityLabel,x=>x.Type);
        return product=>{
            var assigned=sets[product.EntityLabel].ToArray();
            if(assigned.Length==0)assigned=types[product.EntityLabel].SelectMany(id=>sets[id]).ToArray();
            if(assigned.Length==0)return null;
            var candidates=assigned.Select(m=>m switch {
                IIfcMaterialLayerSetUsage usage=>usage.ForLayerSet,
                IIfcMaterialLayerSet direct=>direct,
                _=>null
            }).OfType<IIfcMaterialLayerSet>().DistinctBy(s=>s.EntityLabel).ToArray();
            if(candidates.Length==0)return null;
            if(assigned.Length==1 && candidates.Length==1 && candidates[0].MaterialLayers.Count is >0 and <=100)
            {
                var layers=candidates[0].MaterialLayers.Select(l=>new IfcLayerEvidence(
                    l.Material?.Name.ToString(),l.LayerThickness*unit)).ToArray();
                if(layers.All(l=>double.IsFinite(l.ThicknessM) && l.ThicknessM>=0))return layers;
            }
            notes.Add(product.GlobalId.ToString()+" · Mehrdeutiger oder ungültiger Schichtaufbau. Manuell prüfen.");
            return null;
        };
    }
}
