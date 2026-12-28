using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

// Portable inspection only. No supplier data, customer names or performance fields are embedded.
public static class EquipmentLibrary
{
    public sealed record Option(string Caption,EquipmentSymbol Symbol);
    public record ProjectPart(string Caption,Func<EquipmentSymbol> Create);

    // Keep the last calculated geometry independent of unsaved changes in either dialog.
    public static List<ProjectPart> InProject(BuildingFloorResult study,bool identify=false)
    {
        var input=study.Input;
        var sizes=input.Equipment??new EquipmentSizes();
        double feed=input.Distribution?.FeedBoreM??.015;
        int panels=0,viaHeader=0,floor=0,direct=0;
        var parts=new List<ProjectPart>();
        foreach(var room in study.Rooms)
        {
            string label=identify?room.Input.Name+" · ":"";
            foreach(var group in room.Input.Heating?.Groups()??[])
            {
                if(group.Input is not {WidthM:double width,HeightM:double height,DepthM:double depth})continue;
                parts.Add(new($"{label}Heizkörper {++panels} · {width*1000:G5} × {height*1000:G5} mm",
                    ()=>GenericEquipment.Radiator("r",width,depth,height,feed,group.Input.Ports)));
                if(room.RadiatorTargetW<=0||group.Input.Resolve(room.Input.Heating!.FloorShare).Layout==null)continue;
                if(group.Input.ViaHeader)viaHeader+=group.Input.Count;
                else direct+=group.Input.Count;
            }
            foreach(var run in room.Runs)
            {
                var curve=run.SurfaceCalculation!.Case.Input.Characteristic;
                parts.Add(new($"{label}Kreis {++floor} · {run.Coil.SpacingM*1000:G4} mm · Feld {run.Coil.LengthM:N1} m",
                    ()=>GenericEquipment.Circuit("f",run.Coil.Segments,curve.PipeInsideM,curve.PipeOutsideM,run.Coil.SpacingM,input.LeadDepthM)));
            }
        }
        void Header(string title,int count,double bore,HeaderSize h)
        {
            if(count==0)return;
            parts.Add(new($"{title} · {count} belegte Abgänge",()=>GenericEquipment.Manifold(
                [("main",feed),..Enumerable.Range(1,count).Select(i=>("HK"+i,bore))],h)));
        }
        Header("FBH-Verteiler",floor,sizes.Coil.Bore(),sizes.FloorHeader);
        Header("HK-Verteiler",viaHeader,feed,sizes.RadiatorHeader);
        if(floor>0)parts.Add(new("Regelventil · FBH",()=>GenericEquipment.Valve("f",sizes.Coil.Bore(),sizes.Valve,true)));
        if(viaHeader>0)parts.Add(new("Regelventil · HK-Verteiler",()=>GenericEquipment.Valve("r",feed,sizes.Valve,true)));
        if(direct>0)parts.Add(new("Regelventil · HK direkt",()=>GenericEquipment.Valve("r",feed,sizes.Valve)));
        int count=direct+(viaHeader>0?1:0)+(floor>0?1:0);
        if(count>0)
        {
            var feeds=Enumerable.Range(1,count).Select(i=>("out"+i,feed)).ToArray();
            parts.Add(new($"Umwälzpumpe · {count} Abgänge",()=>GenericEquipment.Plant(feeds,feed,sizes).Pump));
            parts.Add(new($"Erzeuger · {count} Rückläufe",()=>GenericEquipment.Plant(feeds,feed,sizes).Source));
        }
        return parts;
    }

    public static List<Option>[] Variants(BuildingFloorResult? study=null)
    {
        var sizes=study?.Input.Equipment??new EquipmentSizes();
        var library=GenericEquipment.Gallery(sizes);
        var views=Enumerable.Range(0,6).Select(_=>new List<Option>()).ToArray();
        void Add(int i,string title,EquipmentSymbol symbol)=>views[i].Add(new(title,symbol));
        if(study!=null)
        {
            foreach(var part in InProject(study))
            {
                var symbol=part.Create();
                Add(Array.FindIndex(library,s=>s.Kind==symbol.Kind),part.Caption,symbol);
            }
            for(int i=0;i<library.Length;i++)Add(i,"Projektvorlage · Beispiel",library[i]);
            Add(4,"HK · Beispiel",EquipmentEditor.Preview(sizes,SizeGroup.RadiatorHeader));
            return views;
        }
        foreach(var (end,label) in new[]{(RadiatorEnd.BottomRight,"Unten rechts"),(RadiatorEnd.BottomLeft,"Unten links"),
            (RadiatorEnd.BottomCentre,"Unten Mitte"),(RadiatorEnd.Left,"Links"),(RadiatorEnd.Right,"Rechts")})
            Add(0,label+(end is RadiatorEnd.Left or RadiatorEnd.Right?" · 550 mm":" · 50 mm"),
                GenericEquipment.Radiator("r",1,.102,.6,.015,new(end)));
        Add(0,"Plan · Mitte · Vorlauf rechts",GenericEquipment.Radiator("r",1.2,.102,.6,.015,new(RadiatorEnd.BottomCentre,Reverse:true,Smooth:true)));
        Add(1,"95 mm · Handrad vorn",library[1]);
        Add(1,"95 mm · Handrad hinten",GenericEquipment.Valve("v",.015,new(Rear:true)));
        Add(2,"180 mm · Bedienung vorn",library[2]);
        Add(2,"130 mm · Bedienung vorn",GenericEquipment.Plant([("main",.025)],.025,new(){Pump=new(LengthM:.13)}).Pump);
        Add(2,"180 mm · Bedienung hinten",GenericEquipment.Plant([("main",.025)],.025,new(){Pump=new(Rear:true)}).Pump);
        Add(3,"440 × 720 × 335 mm",library[3]);
        Add(3,"440 × 720 × 369 mm",GenericEquipment.Plant([("main",.025)],.025,new(){Cabinet=new(DepthM:.369)}).Source);
        foreach(int n in new[]{6,2,3,4,5,7,8,9,10,11,12,13,14})
            Add(4,$"{n} Kreise · 50 / 195 mm",GenericEquipment.Manifold(
                [("main",.025),..Enumerable.Range(1,n).Select(i=>("HK"+i,.012))]));
        Add(4,"6 Kreise · rechts · Vorlauf unten",GenericEquipment.Gallery(new(){FloorHeader=new(FeedRight:true,SupplyBelow:true)})[4]);
        Add(5,"16 × 2 mm · Raster 150 mm",library[5]);
        Add(5,"14 × 2 mm · Raster 120 mm",GenericEquipment.Gallery(new(){Coil=new(.014,.002)},pitch:.12,lanes:8)[5]);
        Add(5,"16 × 2 mm · Raster 200 mm",GenericEquipment.Gallery(pitch:.2,lanes:5)[5]);
        foreach(var (pattern,name) in new[]{(CoilPattern.DoubleMeander,"Doppelmäander"),
            (CoilPattern.Bifilar,"Bifilare Schnecke"),(CoilPattern.Hybrid,"Schnecke mit Mäanderkern")})
            Add(5,name+" · 150 mm",GenericEquipment.Gallery(pattern:pattern)[5]);
        return views;
    }

    public static string Render(bool html,BuildingFloorResult? study=null)
    {
        var options=Variants(study);
        if(!html)return JsonSerializer.Serialize(options.Select(list=>list[0].Symbol),Engine.Json);
        using var reader=new StreamReader(typeof(Engine).Assembly.GetManifestResourceStream("LoopForge.Equipment.html")!);
        return reader.ReadToEnd().Replace("__LIBRARY__",JsonSerializer.Serialize(options,
            new JsonSerializerOptions(Engine.Json){WriteIndented=false}),StringComparison.Ordinal);
    }
}
