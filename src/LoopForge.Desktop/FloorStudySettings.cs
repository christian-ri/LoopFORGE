using Avalonia.Controls;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        Control Settings()
        {
            var b=Stack(14);
            if(project.IfcSource is {} ifc)b.Children.Add(IfcPanel(ifc));
            if(model.EnvelopeSource is {} source && levelId==BuildingLayout.GroundId)
            {
                var areas=ModelEnvelopeAnalysis.Analyze(model);
                var panel=Stack(8,T("Revit · thermische Hülle",17,Ink,true),
                    Note($"{source.Inserts.Length} Einbauten im Wandbestand. Öffnungsmaße und U-Werte separat erfassen. Wandaufbauten sind Annahmen."),
                    Note("Achsmaße für die Raumgrenzen, lichte Flächen für die Verlegung. Oben und unten sind zugeordnete Modellflächen. Fehlende Zuordnungen und angrenzende Geschosse prüfen."));
                foreach(var room in model.Rooms)
                {
                    var area=areas[room.Id];
                    panel.Children.Add(StudioAction(room.Name,()=>{Select(room.Id);Navigate(PlanView);}));
                    panel.Children.Add(Note($"Außen {area.ExteriorM2:N2} · innen {area.SharedM2:N2} · Öffnungen {area.OpeningM2:N2} m² · "+
                        $"oben {area.TopM2:N2} · unten {area.BottomM2:N2} m² · ohne Bauteil {area.UnassignedM2:N2} m² · Außenwand mit Öffnungen {area.ExteriorConductanceWK:N2} W/K · {area.UnresolvedSegments} offene Kanten"));
                }
                panel.Children.Add(Note("Einzelgeschossrechnung mit Dach gegen Außenluft und Boden gegen Erdreich. Nur bei passenden Randbedingungen verwenden.","#945017"));
                panel.Children.Add(StudioAction(model.ReviewedModelAssumptions?"Prüfung zurücknehmen":"Aufbauten, Öffnungen und Randbedingungen geprüft",
                    ()=>Change(model with { ReviewedModelAssumptions=!model.ReviewedModelAssumptions })));
                b.Children.Add(Box(panel));
            }
            b.Children.Add(Box(Stack(10,T("Standort und Auslegungsklima",17,Ink,true),
                Note(model.Site is {} site?$"{site.Municipality} {site.PostalCode} · {site.Country} · {model.OutsideC:N1} °C\n{ClimateSource(site)}":
                    "Ort, PLZ und Norm-Außentemperatur aus einer dokumentierten Quelle erfassen."),
                Row(ButtonFor("Standort bearbeiten",async()=>await Try(EditSite),true),
                    ButtonFor("BWP-Klimakarte",()=>_=Try(async()=>
                        await owner.Launcher.LaunchUriAsync(new Uri("https://www.waermepumpe.de/werkzeuge/klimakarte/"))))))));
            var layout=model.Layout??BuildingLayout.Default();
            b.Children.Add(ButtonFor("Heizkörperentwürfe mit Katalog abgleichen",async()=>await Try(async()=>{
                var review=PanelLibrary.ReviewDrafts(model);
                if(review.Changes==0){SetNote("Keine unveränderten, passenden Katalogentwürfe vorhanden.");return;}
                await Form("Kennlinien übernehmen",Note($"{review.Changes} Positionen mit dem geprüften Katalog verknüpfen? Die Leistung wird nur an belegten Temperaturpunkten angerechnet."),
                    ()=>{Change(review.Candidate);return Task.FromResult(true);});
            })));
            b.Children.Add(Box(Stack(10,T("Geschosse und Dach",17,Ink,true),
                Note(string.Join(" · ",layout.Levels.OrderBy(l=>l.BaseM).Select(l=>$"{l.Name} {l.BaseM:+0.00;-0.00;0.00} m / {l.HeightM:N2} m"))),
                ButtonFor("Gebäudeaufbau bearbeiten",async()=>await Try(EditLayout)))));
            b.Children.Add(Box(Stack(8,T("Geschossdecken und frei liegende Böden",17,Ink,true),
                Note($"Geschossdecke {model.InterstoreyU?.ToString("N3")??"offen"} · Boden gegen Außenluft {model.ExposedFloorU?.ToString("N3")??"offen"} W/(m²K)"),
                ButtonFor("U-Werte bearbeiten",async()=>await Try(EditSlabs)))));
            b.Children.Add(Box(Stack(10,T("Heizsystem und Grenzen",17,Ink,true),Note(model.Origin),
                ButtonFor("Heizsystem bearbeiten",async()=>await Try(EditBuilding)),
                Note($"Außen {model.OutsideC:N1} °C · Erdreich {model.GroundC:N1} °C · Vorlauf / Rücklauf {model.FlowC:N1}/{model.ReturnC:N1} °C\n"+
                $"Rohr 16 × 2 mm · Längengrenze {model.MaxLengthM:N0} m · Rohrdruckverlust bis {model.MaxDropKPa:N0} kPa"))));
            b.Children.Add(Box(Stack(10,T("Materialien und Widerstände",17,Ink,true),
                AssemblyRow("Dachdecke",model.Roof,x=>model with {Roof=x}),
                AssemblyRow("Bodenplatte",model.Ground,x=>model with {Ground=x}),
                WallTypeSettings())));
            b.Children.Add(ButtonFor("Weiter zum Grundriss",()=>{view=PlanView;Rebuild();},true));
            b.Children.Add(ButtonFor("Speichern als …",async()=>await Try(async()=>{string? previous=location;string? hash=savedHash;
                location=null;savedHash=null;
                try {await SaveStudy();}
                finally {if(location==null){location=previous;savedHash=hash;}}
            })));
            return new ScrollViewer{Content=b};
        }

        static WrapPanel WrapPanelFor(params Control[] children)
        {
            var p=new WrapPanel();
            foreach(var c in children){c.Margin=new(0,0,6,6);p.Children.Add(c);}
            return p;
        }

        Control AssemblyRow(string label,AssemblyInput a,Func<AssemblyInput,FloorBuilding> update) =>
            GridOf("*,Auto",Stack(4,T($"{label}   ·   U {1/a.Resistance:N3} W/(m²K)",14,Ink,true),
                Note($"{a.Name} · R {a.Resistance:N3} m²K/W · {string.Join(", ",a.Layers.Select(l=>l.Name))}")),
                ButtonFor("Schichten",async()=>await Try(()=>EditAssembly(label,a,update))));

        async Task EditAssembly(string label,AssemblyInput a,Func<AssemblyInput,FloorBuilding> update)
        {
            var fields=Stack(12);
            var name=Entry(fields,"Aufbau",a.Name);
            if(a.ReviewedUWm2K is double u)
                fields.Children.Add(Note($"Revit-U-Wert {u:G4} W/(m²K). Beim Übernehmen dieses Editors wird der Wert aus den Schichten neu ermittelt."));
            var boundary=NumberEntry(fields,"R Übergänge / Randbedingungen · m²K/W",a.BoundaryM2KW);
            var layers=new List<Func<Layer?>>();
            void Add(Layer? l)
            {
                var pane=Stack(6);
                var material=Entry(pane,"Material (leer entfernt die Schicht)",l?.Name);
                var depth=NumberEntry(pane,"Dicke · cm",l==null?0:l.ThicknessM*100);
                var lambda=NumberEntry(pane,"Wärmeleitfähigkeit λ · W/(mK)",l?.ConductivityWMK??.035);
                fields.Children.Insert(fields.Children.Count-1,Box(pane,pad:9));
                layers.Add(()=>string.IsNullOrWhiteSpace(material.Text)?null:new(material.Text,depth()/100,lambda()));
            }
            fields.Children.Add(ButtonFor("Schicht hinzufügen",()=>Add(null)));
            foreach(var l in a.Layers)Add(l);
            await Form(label,fields,()=>{Change(update(new(name.Text??"",boundary(),layers.Select(l=>l()).OfType<Layer>().ToArray())));return Task.FromResult(true);});
        }

        async Task EditSlabs()
        {
            var fields=Stack(8,Note("Die Geschossdecke wird für angrenzende Räume mit unterschiedlichen Solltemperaturen benötigt. Der Boden gegen Außenluft gilt zum Beispiel für einen Überhang."));
            var between=Entry(fields,"Geschossdecke · W/(m²K)",model.InterstoreyU?.ToString("G10"));
            var exposed=Entry(fields,"Boden gegen Außenluft · W/(m²K)",model.ExposedFloorU?.ToString("G10"));
            double? Read(TextBox value,string label)=>string.IsNullOrWhiteSpace(value.Text)?null:ParseNumber(value.Text,label);
            await Form("U-Werte der horizontalen Bauteile",fields,()=>{
                Change(model with {InterstoreyU=Read(between,"Geschossdecke"),ExposedFloorU=Read(exposed,"Boden gegen Außenluft")});
                return Task.FromResult(true);
            });
        }

        async Task EditBuilding()
        {
            var fields=Stack(10);
            var name=Entry(fields,"Projektname",model.Name);
            var earth=NumberEntry(fields,"Angenommene Erdreichstemperatur · °C",model.GroundC);
            var supply=NumberEntry(fields,"Vorlauf · °C",model.FlowC);
            var ret=NumberEntry(fields,"Rücklauf · °C",model.ReturnC);
            var uw=NumberEntry(fields,"Fenster / Türen · W/(m²K)",model.OpeningUw);
            var up=NumberEntry(fields,"Trennwand · W/(m²K)",model.PartitionU);
            var limit=NumberEntry(fields,"Maximale Kreislänge · m",model.MaxLengthM);
            var pressure=NumberEntry(fields,"Maximaler Rohrdruckverlust je Kreis · kPa",model.MaxDropKPa);
            var lead=NumberEntry(fields,"Angenommene Anbindetiefe · cm",model.LeadDepthM*100);
            await Form("Heizsystem und Grenzen",fields,()=>{
                Change(model with {Name=name.Text??"",GroundC=earth(),FlowC=supply(),ReturnC=ret(),
                    OpeningUw=uw(),PartitionU=up(),MaxLengthM=limit(),MaxDropKPa=pressure(),LeadDepthM=lead()/100});
                return Task.FromResult(true);
            });
        }
    }
}
