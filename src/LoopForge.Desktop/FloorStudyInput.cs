using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using Point = LoopForge.Core.Point;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        bool calibrated;
        static readonly FilePickerFileType ProjectType=new("LoopFORGE Gebäude"){Patterns=[ProjectFormat.Pattern,"*.json"]};
        static readonly FilePickerFileType SaveType=new("LoopFORGE Projekt"){Patterns=[ProjectFormat.Pattern]};

        async Task Open()
        {
            if(dirty && !await ConfirmClose())return;
            var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Gebäudestudie öffnen",FileTypeFilter=[ProjectType]});
            if(files.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            var bytes=Engine.Read(path);
            var opened=Engine.Parse<FloorBuilding>(bytes);
            var checkedPlan=BuildingFloor.Calculate(opened,false);
            reference?.Image.Dispose();reference=null;calibrated=false;
            viewport.Fit();
            model=opened;location=ProjectFormat.IsCurrent(path)?path:null;
            savedHash=location!=null?ProjectFiles.Fingerprint(bytes):null;geometry=checkedPlan;result=null;dirty=false;
            roomId=model.Rooms.FirstOrDefault()?.Id;draw=null;first=null;view=0;
            note="Gebäudestudie geöffnet. Heizlast oder Kreise berechnen.";
            Rebuild();
        }
        async Task SaveStudy()
        {
            string? path=location;
            string? expected=savedHash;
            if(path==null)
            {
                var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Gebäudestudie speichern",
                    SuggestedFileName="Gebäude."+ProjectFormat.Extension,DefaultExtension=ProjectFormat.Extension,
                    ShowOverwritePrompt=true,FileTypeChoices=[SaveType]});
                path=file?.TryGetLocalPath();
                if(path==null)return;
                if(File.Exists(path))expected=ProjectFiles.Fingerprint(Engine.Read(path));
            }
            string target=Path.GetFullPath(path);
            savedHash=await Task.Run(()=>ProjectFiles.Save(target,model,expected));
            location=target;
            dirty=false;note="Gespeichert · "+target;Rebuild();
        }
        string? savedHash;
        async Task ExportStudy()
        {
            var computed=result;
            if(computed==null)return;
            var picked=await StorageProvider.OpenFolderPickerAsync(new(){Title="Ziel für den Ausgabeordner wählen"});
            if(picked.FirstOrDefault()?.TryGetLocalPath() is not string folder)return;
            string path=Path.Combine(folder,"LoopFORGE-Fußboden-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            await Task.Run(()=>BuildingExport.Write(computed,path));
            SetNote("Export abgeschlossen · "+path);
        }
        async Task<bool> ConfirmClose()
        {
            bool discard=false;
            bool ok=await Form("Änderungen an der Gebäudestudie",Stack(12,Note("Die Studie enthält ungespeicherte Eingaben."),
                new CheckBox{Content="Änderungen verwerfen"}.ListenChecked(value=>discard=value)),
                ()=>Task.FromResult(true),"Fortfahren");
            if(!ok)return false;
            if(discard)return true;
            await SaveStudy();
            return !dirty;
        }

        async Task<bool> Form(string name,Control form,Func<Task<bool>> apply,string label="Übernehmen")
        {
            var w=new Window{Title=name,Width=530,Height=590,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false,Background=B(Paper)};
            var alert=Note("", "#A44121");
            var accept=ButtonFor(label,async()=>{
                try {if(await apply())w.Close(true);}
                catch(Exception e){alert.Text=Describe(e);}
            },true);
            var toolbar=Row(ButtonFor("Abbrechen",()=>w.Close(false)),accept);
            toolbar.HorizontalAlignment=HorizontalAlignment.Right;
            var panel=Vertical("Auto,*,Auto,Auto",T(name,19,Ink,true),new ScrollViewer{Content=form},alert,toolbar);
            panel.Margin=new(18);
            w.Content=panel;
            return await w.ShowDialog<bool>(this);
        }

        static TextBox Entry(StackPanel panel,string title,string? text)
        {
            var t=new TextBox{Text=text,FontSize=14};
            panel.Children.Add(Stack(4,T(title,12,Muted),t));
            return t;
        }

        static Func<double> NumberEntry(StackPanel panel,string title,double value)
        {
            var field=Entry(panel,title,value.ToString("G10"));
            return ()=>ParseNumber(field.Text,title);
        }

        Control Settings()
        {
            var b=Stack(14);
            var drawingOptions=WrapPanelFor(
                ButtonFor("JPG / PNG laden",async()=>await Try(OpenImage)),
                ButtonFor("Maßstab setzen",()=>StartDraw("scale")),
                ButtonFor("Raum zeichnen",()=>StartDraw("room"),true),
                ButtonFor("Verlegefläche zeichnen",()=>StartDraw("panel")),
                ButtonFor("Außenwand einzeichnen",()=>StartDraw("wall")),
                ButtonFor("Fenster / Tür eingeben",async()=>await Try(EditOpening)),
                ButtonFor("Verteiler setzen",()=>StartDraw("manifold")));
            b.Children.Add(Box(Stack(12,T("Grundriss erfassen",17,Ink,true),
                Note("JPG oder PNG als Unterlage laden. Eine bekannte Maßlinie anklicken und ihre Länge eingeben. " +
                "Räume über zwei Ecken zeichnen. Verlegefläche und außenliegende Wandsegmente am gewählten Raum ergänzen."),
                drawingOptions,
                T(reference==null?"Unterlage optional. Freihandzeichnung im Meterraster.":
                    calibrated?"Unterlage kalibriert":"Bild geladen · Maßstab setzen",13,Blue,true))));
            b.Children.Add(Box(Stack(10,T("Klima und Heizsystem",17,Ink,true),Note(model.Origin),
                ButtonFor("Gebäude- und Grenzwerte",async()=>await Try(EditBuilding)),
                Note($"Außen {model.OutsideC:N1} °C · Erdreich {model.GroundC:N1} °C · Vorlauf / Rücklauf {model.FlowC:N1}/{model.ReturnC:N1} °C\n"+
                $"Rohr 16 × 2 mm · Längengrenze {model.MaxLengthM:N0} m · Rohrdruckverlust bis {model.MaxDropKPa:N0} kPa"))));
            b.Children.Add(Box(Stack(10,T("Materialien und Widerstände",17,Ink,true),
                AssemblyRow("Außenwand",model.Wall,x=>model with {Wall=x}),
                AssemblyRow("Dachdecke",model.Roof,x=>model with {Roof=x}),
                AssemblyRow("Bodenplatte",model.Ground,x=>model with {Ground=x}),
                Note($"Öffnungen U {model.OpeningUw:N2} W/(m²K) · Trennwand U {model.PartitionU:N2} W/(m²K)"))));
            if(Room!=null)b.Children.Add(Box(Stack(10,T(Room.Name,17,Ink,true),
                WrapPanelFor(ButtonFor("Raum bearbeiten",async()=>await Try(EditRoom)),
                    ButtonFor("Verlegeflächen leeren",()=>{try{Change(model with {Rooms=model.Rooms.Select(r=>r.Id==roomId?r with{HeatingAreas=[]}:r).ToArray()});}catch(Exception e){SetNote(Describe(e),true);}}),
                    ButtonFor("Raum entfernen",async()=>await Try(RemoveRoom))))));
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

        async Task EditBuilding()
        {
            var fields=Stack(10);
            var name=Entry(fields,"Projektname",model.Name);
            var outside=NumberEntry(fields,"Auslegungs-Außentemperatur · °C",model.OutsideC);
            var earth=NumberEntry(fields,"Angenommene Erdreichstemperatur · °C",model.GroundC);
            var supply=NumberEntry(fields,"Vorlauf · °C",model.FlowC);
            var ret=NumberEntry(fields,"Rücklauf · °C",model.ReturnC);
            var uw=NumberEntry(fields,"Fenster / Türen · W/(m²K)",model.OpeningUw);
            var up=NumberEntry(fields,"Trennwand · W/(m²K)",model.PartitionU);
            var limit=NumberEntry(fields,"Maximale Kreislänge · m",model.MaxLengthM);
            var pressure=NumberEntry(fields,"Maximaler Rohrdruckverlust je Kreis · kPa",model.MaxDropKPa);
            var lead=NumberEntry(fields,"Angenommene Anbindetiefe · cm",model.LeadDepthM*100);
            await Form("Gebäude- und Grenzwerte",fields,()=>{
                Change(model with {Name=name.Text??"",OutsideC=outside(),GroundC=earth(),FlowC=supply(),ReturnC=ret(),
                    OpeningUw=uw(),PartitionU=up(),MaxLengthM=limit(),MaxDropKPa=pressure(),LeadDepthM=lead()/100});
                return Task.FromResult(true);
            });
        }

        async Task EditRoom()
        {
            if(Room is not {} r)return;
            var fields=Stack(10);
            var name=Entry(fields,"Raumname",r.Name);
            var temp=NumberEntry(fields,"Solltemperatur · °C",r.SetpointC);
            var height=NumberEntry(fields,"Lichte Höhe · m",r.HeightM);
            var ach=NumberEntry(fields,"Effektiver Luftwechsel · 1/h",r.AirChangesPerHour);
            var mat=Entry(fields,"Bodenbelag",r.Finish);
            var resist=NumberEntry(fields,"Widerstand Belag · m²K/W",r.FinishM2KW);
            var limit=NumberEntry(fields,"Grenze mittlere Bodenoberfläche · °C",r.SurfaceLimitC);
            fields.Children.Add(Note($"{r.Exterior.Length} Außenwandsegmente · {r.Exterior.Sum(f=>f.OpeningAreaM2):N2} m² Öffnungen"));
            await Form("Raumwerte",fields,()=>{
                ReplaceRoom(r with{Name=name.Text??"",SetpointC=temp(),HeightM=height(),AirChangesPerHour=ach(),
                    Finish=mat.Text??"",FinishM2KW=resist(),SurfaceLimitC=limit()});
                return Task.FromResult(true);
            });
        }
        void ReplaceRoom(FloorRoom room)=>Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?room:r).ToArray()});

        async Task RemoveRoom()
        {
            if(Room is not {} r)return;
            await Form("Raum entfernen",Note($"{r.Name} aus dieser Studie entfernen. Die Kreise werden bei der nächsten Berechnung neu erzeugt."),
                ()=>{Change(model with {Rooms=model.Rooms.Where(x=>x.Id!=r.Id).ToArray(),
                    Partitions=model.Partitions.Where(p=>p.A!=r.Id&&p.B!=r.Id).ToArray()});return Task.FromResult(true);},"Entfernen");
        }

        async Task EditOpening()
        {
            if(Room is not {} r || r.Exterior.Length==0){SetNote("Zuerst einen Raum auswählen und dessen Außenwand einzeichnen.",true);return;}
            var fields=Stack(10);
            var values=r.Exterior.Select((face,i)=>
            {
                double length=Math.Sqrt(Math.Pow(face.End.X-face.Start.X,2)+Math.Pow(face.End.Y-face.Start.Y,2));
                fields.Children.Add(T($"Außenwand {i+1}   ·   {length:N2} m",14,Ink,true));
                var kind=Entry(fields,"Öffnung / Typ",face.Opening);
                var area=NumberEntry(fields,"Fenster- und Türfläche · m²",face.OpeningAreaM2);
                return (Func<PlanFace>)(()=>face with {Opening=kind.Text??"",OpeningAreaM2=area()});
            }).ToArray();
            await Form("Fenster und Türen",fields,()=>{
                ReplaceRoom(r with {Exterior=values.Select(read=>read()).ToArray()});return Task.FromResult(true);
            });
        }

        async Task OpenImage()
        {
            var list=await StorageProvider.OpenFilePickerAsync(new(){Title="Grundriss als Bild wählen",
                FileTypeFilter=[new FilePickerFileType("Grundrissbild"){Patterns=["*.jpg","*.jpeg","*.png"]}]});
            if(list.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            if(new FileInfo(path).Length>25_000_000)throw new IOException("Bild auf höchstens 25 MB verkleinern.");
            var bitmap=new Bitmap(path);
            reference?.Image.Dispose();
            reference=new(bitmap,14.0/bitmap.PixelSize.Width,new(0,0));
            viewport.Fit();
            calibrated=false;
            StartDraw("scale");
        }

        void StartDraw(string action)
        {
            if(action=="scale" && reference==null){SetNote("Zuerst ein Bild laden.",true);return;}
            if((action is "room" or "panel" or "wall") && reference!=null && !calibrated)
            {SetNote("Bitte zuerst den Bildmaßstab setzen.",true);return;}
            if((action is "panel" or "wall") && Room==null){SetNote("Zuerst einen Raum im Grundriss auswählen.",true);return;}
            first=null;draw=action;view=0;
            note=action switch {
                "scale"=>"Ersten Punkt einer horizontalen oder vertikalen Maßlinie wählen.",
                "manifold"=>"Verteilerposition im Grundriss anklicken.",
                "wall"=>"Anfang und Ende eines Außenwandsegments wählen.",
                "panel"=>"Gegenüberliegende Ecken der freien Verlegefläche wählen.",
                _=>"Gegenüberliegende Raumecken wählen."};
            Rebuild();
        }

        async Task PlanClick(Point p)
        {
            if(draw=="manifold"){draw=null;Change(model with {Manifold=p});return;}
            if(first is not {} a){first=p;note="Zweiten Punkt wählen · Esc bricht ab.";Rebuild();return;}
            var mode=draw;first=null;draw=null;
            if(mode=="scale" && reference is {} image)
            {
                double measured=Math.Sqrt(Math.Pow(p.X-a.X,2)+Math.Pow(p.Y-a.Y,2));
                if(measured<.01){SetNote("Zwei unterschiedliche Punkte wählen.",true);return;}
                var fields=Stack(12);
                var length=NumberEntry(fields,"Tatsächliche Länge dieser Strecke · m",1);
                await Form("Bildmaßstab",fields,()=>{
                    var factor=length()/measured;
                    if(!(factor is >= .001 and <= 100))throw new InvalidDataException("Streckenlänge prüfen.");
                    reference=image with {MetresPerPixel=image.MetresPerPixel*factor,
                        Origin=new(a.X+(image.Origin.X-a.X)*factor,a.Y+(image.Origin.Y-a.Y)*factor)};
                    viewport.Fit();
                    calibrated=true;return Task.FromResult(true);
                });
                note=calibrated?"Bild skaliert. Raum zeichnen oder weitere Eingaben ergänzen.":"Maßstab noch offen.";
                Rebuild();return;
            }
            if(mode=="wall" && Room is {} wall)
            {
                if(a==p)throw new InvalidDataException("Zwei unterschiedliche Punkte wählen.");
                ReplaceRoom(wall with { Exterior=[..wall.Exterior,new(a,p,0,"")] });return;
            }
            var rect=new PlanBox(Math.Min(a.X,p.X),Math.Min(a.Y,p.Y),Math.Abs(a.X-p.X),Math.Abs(a.Y-p.Y));
            if(rect.Width<.1 || rect.Height<.1){Rebuild();SetNote("Zwei Ecken mit mindestens 10 cm Abstand in beiden Achsen wählen.",true);return;}
            if(mode=="panel" && Room is {} room)
            {
                ReplaceRoom(room with {HeatingAreas=[..room.HeatingAreas,rect]});return;
            }
            if(mode=="room")
            {
                int i=1;
                while(model.Rooms.Any(r=>r.Id==$"R-{i:D2}"))i++;
                var id=$"R-{i:D2}";
                var next=new FloorRoom(id,$"Raum {i}",[rect],[rect],[],20,2.55,.5,"Fliese",.015,29,
                    new(rect.X,rect.Center.Y));
                roomId=id;Change(model with {Rooms=[..model.Rooms,next]});
            }
        }
    }
}

internal static class FloorCheckBoxEvents
{
    public static CheckBox ListenChecked(this CheckBox box,Action<bool> changed)
    {
        box.IsCheckedChanged+=(_,_)=>changed(box.IsChecked==true);
        return box;
    }
}
