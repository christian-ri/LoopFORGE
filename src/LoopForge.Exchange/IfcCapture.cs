using System.Security.Cryptography;
using LoopForge.Core;
using Xbim.Ifc;
using Xbim.Ifc4.Interfaces;
using Xbim.IO;

namespace LoopForge.Exchange;

public sealed class IfcWithoutSpacesException() : IOException("Keine IfcSpace-Räume enthalten.");

public static partial class Ifc
{
    // BIM-14 / PHY-003. Extract a self-contained snapshot while the xBIM store is open.
    public static IfcSnapshot Capture(string path)
    {
        try
        {
            using var file=File.OpenRead(path);
            if(file.Length>128*1024*1024)throw new InvalidDataException("IFC-Datei größer als 128 MiB.");
            var revision=Convert.ToHexString(SHA256.HashData(file));
            file.Position=0;
            using var model=IfcStore.Open(file,StorageType.Ifc,XbimModelType.MemoryModel);
            return Capture(model,revision);
        }
        catch(Exception e) when(e is not (IOException or UnauthorizedAccessException or InvalidDataException or OutOfMemoryException))
        {
            throw new InvalidDataException("IFC-Datei nicht lesbar. "+e.Message,e);
        }
    }

    static IfcSnapshot Capture(IfcStore model,string revision)
    {
        var items=model.Instances;
        var projects=items.OfType<IIfcProject>().ToArray();
        if(projects.Length!=1 || projects[0].UnitsInContext?.Units.OfType<IIfcNamedUnit>()
            .Count(u=>u.UnitType==IfcUnitEnum.LENGTHUNIT)!=1)
            throw new InvalidDataException("Ein IFC-Projekt mit eindeutiger Längeneinheit erforderlich.");
        double unit=1/model.ModelFactors.OneMetre;
        if(!double.IsFinite(unit) || unit<=0)throw new InvalidDataException("Ungültige IFC-Einheit.");
        var relevant=items.OfType<IIfcProduct>().Where(p=>p is IIfcSpace or IIfcBuildingStorey or
            IIfcWall or IIfcWindow or IIfcDoor or IIfcSlab or IIfcRoof or IIfcOpeningElement).Take(10001).ToArray();
        if(!relevant.Any(p=>p is IIfcSpace))throw new IfcWithoutSpacesException();
        if(items.OfType<IIfcBuilding>().Skip(1).Any())
            throw new InvalidDataException("Mehrere Gebäude in einer Datei. Jedes Gebäude separat als IFC exportieren.");
        if(relevant.Length>10000)throw new InvalidDataException("Mehr als 10.000 IFC-Objekte.");
        static string Id(IIfcRoot p)=>p.GlobalId.ToString();
        var ids=relevant.Select(Id).Append(Id(projects[0])).ToArray();
        if(ids.Any(id=>id.Length!=22 || id[0] is <'0' or >'3' ||
                !id.All(c=>char.IsAsciiLetterOrDigit(c) || c is '$' or '_')) || ids.Distinct().Count()!=ids.Length)
            throw new InvalidDataException("IFC-GlobalId fehlt, ist ungültig oder mehrfach vergeben.");
        var notes=new List<string>();
        var levels=relevant.OfType<IIfcBuildingStorey>().ToArray();
        if(levels.Length==0)throw new InvalidDataException("IfcBuildingStorey fehlt. Geschosse im Export ergänzen.");
        var parent=new Dictionary<int,int>();
        void Parent(int child,int owner)
        {
            if(!parent.TryAdd(child,owner) && parent[child]!=owner)
                throw new InvalidDataException("Mehrdeutige IFC-Geschosszuordnung.");
        }
        foreach(var rel in items.OfType<IIfcRelAggregates>())
            foreach(var child in rel.RelatedObjects)Parent(child.EntityLabel,rel.RelatingObject.EntityLabel);
        foreach(var rel in items.OfType<IIfcRelContainedInSpatialStructure>())
            foreach(var child in rel.RelatedElements)Parent(child.EntityLabel,rel.RelatingStructure.EntityLabel);
        var byLabel=levels.ToDictionary(x=>x.EntityLabel,Id);
        string? Level(IIfcProduct item)
        {
            int label=item.EntityLabel;
            for(int i=0;i<64;i++)
            {
                if(byLabel.TryGetValue(label,out var level))return level;
                if(!parent.TryGetValue(label,out label))return null;
            }
            throw new InvalidDataException("Zyklische oder zu tiefe IFC-Hierarchie.");
        }
        var voids=items.OfType<IIfcRelVoidsElement>().ToDictionary(r=>r.RelatedOpeningElement.EntityLabel,
            r=>Id(r.RelatingBuildingElement));
        var fills=items.OfType<IIfcRelFillsElement>().ToDictionary(r=>r.RelatedBuildingElement.EntityLabel,
            r=>Id(r.RelatingOpeningElement));
        var boundaries=items.OfType<IIfcRelSpaceBoundary>().Where(r=>r.RelatedBuildingElement!=null && r.RelatingSpace is IIfcSpace)
            .ToLookup(r=>r.RelatedBuildingElement.EntityLabel,r=>Id((IIfcSpace)r.RelatingSpace));
        var properties=items.OfType<IIfcRelDefinesByProperties>().Where(r=>r.RelatingPropertyDefinition is IIfcPropertySet)
            .SelectMany(r=>((IIfcPropertySet)r.RelatingPropertyDefinition).HasProperties.OfType<IIfcPropertySingleValue>()
                .Where(v=>v.Name.ToString()=="ThermalTransmittance" && v.NominalValue!=null)
                .SelectMany(v=>r.RelatedObjects.Select(o=>(o.EntityLabel,Value:v))))
            .ToLookup(pair=>pair.EntityLabel,pair=>pair.Value);
        var defaults=projects[0].UnitsInContext!.Units.OfType<IIfcDerivedUnit>()
            .Where(u=>u.UnitType==IfcDerivedUnitEnum.THERMALTRANSMITTANCEUNIT).ToArray();
        var layers=Layers(model,unit,notes);
        var objects=new List<IfcElement>();
        foreach(var p in relevant.OrderBy(Id,StringComparer.Ordinal))
        {
            string id=Id(p);
            string name=(p as IIfcSpace)?.LongName?.ToString()??p.Name?.ToString()??id;
            if(string.IsNullOrWhiteSpace(name))name=id;
            string? level=Level(p);
            double? z=null,height=null;
            Point[] loop=[];
            IfcShell? shell=null;
            if(p is IIfcBuildingStorey storey)
            {
                z=storey.ObjectPlacement!=null?Placement(storey.ObjectPlacement).O.Z*unit:
                    storey.Elevation is {} value?(double)value*unit:null;
                if(z==null || !double.IsFinite(z.Value))throw new InvalidDataException(name+" · Geschosshöhe fehlt.");
            }
            else
            {
                if(p is IIfcSpace && level==null)
                {
                    if(levels.Length!=1)throw new InvalidDataException(name+" · Geschoss nicht eindeutig.");
                    level=Id(levels[0]);notes.Add(name+" · Dem einzigen Geschoss zugeordnet.");
                }
                try
                {
                    var solid=Body(p,unit);
                    z=solid.Base;height=solid.Height;loop=solid.Loop;shell=solid.Shell;
                    if(shell!=null)notes.Add($"{name} · Volumen {shell.VolumeM3:N2} m³ · obere Flächen {shell.UpperM2:N2} m² · Hülle prüfen.");
                }
                catch(Exception e) when(e is InvalidDataException or NotSupportedException)
                {
                    if(p is IIfcSpace)throw new InvalidDataException($"IfcSpace {name} ({id}) · {e.Message}",e);
                    if(!fills.ContainsKey(p.EntityLabel))notes.Add($"{name} ({id}) · Nur Bauteildaten. {e.Message}");
                }
            }
            string kind=p switch
            {
                IIfcBuildingStorey=>"Storey",IIfcSpace=>"Space",IIfcWall=>"Wall",IIfcDoor=>"Door",
                IIfcWindow=>"Window",IIfcSlab=>"Slab",IIfcRoof=>"Roof",_=>"Opening"
            };
            var declarations=properties[p.EntityLabel].DistinctBy(v=>v.EntityLabel).ToArray();
            var raw=declarations.Select(v=>Convert.ToString(v.NominalValue.Value,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            objects.Add(new(id,kind,name,level,voids.GetValueOrDefault(p.EntityLabel)??fills.GetValueOrDefault(p.EntityLabel),
                boundaries[p.EntityLabel].Distinct().Order(StringComparer.Ordinal).ToArray(),loop,z,height,
                raw.Length==0?null:string.Join(" / ",raw)){Shell=shell,DeclaredUWM2K=DeclaredU(declarations,defaults),Layers=layers(p)});
        }
        var spaces=objects.Where(o=>o.Kind=="Space").ToArray();
        var used=objects.Where(o=>o.Kind=="Storey" && spaces.Any(s=>s.StoreyId==o.GlobalId)).ToArray();
        if(used.Length>20 || spaces.Length>600)throw new InvalidDataException("Maximal 20 Geschosse mit je 30 Räumen.");
        double datum=used.OrderBy(l=>Math.Abs(l.BaseM!.Value)).ThenBy(l=>l.BaseM).First().BaseM!.Value;
        var offset=new Point(spaces.Min(r=>r.Footprint.Min(p=>p.X)),spaces.Min(r=>r.Footprint.Min(p=>p.Y)));
        // Suppress transform round-off at a nanometre, below the core's 1e-8 m edge tolerance.
        Position Shift(Position v)=>new(v.X-offset.X,v.Y-offset.Y,v.Z-datum);
        var local=objects.Select(o=>o with {Shell=o.Shell is {} shell?shell with {
            Faces=shell.Faces.Select(f=>f.Select(Shift).ToArray()).ToArray(),
            Eaves=shell.Eaves.Select(e=>new RoofEdge(Shift(e.Start),Shift(e.End))).ToArray()}:null,
            Footprint=o.Footprint.Select(p=>
            new Point(Math.Round(p.X-offset.X,9),Math.Round(p.Y-offset.Y,9))).ToArray(),
            BaseM=o.BaseM is {} bottom?Math.Round(bottom-datum,9):null,
            HeightM=o.HeightM is {} h?Math.Round(h,9):null}).ToArray();
        return new(Id(projects[0]),revision,model.SchemaVersion.ToString(),unit,offset,datum,local,[],[..notes]);
    }
}
