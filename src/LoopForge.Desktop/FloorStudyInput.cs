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
        static readonly FilePickerFileType SaveType=new("LoopFORGE Projekt"){Patterns=[ProjectFormat.Pattern]};

        async Task SaveStudy()
        {
            string? path=location;
            string? expected=savedHash;
            if(path==null)
            {
                var name=string.Concat(project.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
                var file=await owner.StorageProvider.SaveFilePickerAsync(new(){Title="Gebäudestudie speichern",
                    SuggestedFileName=name+"."+ProjectFormat.Extension,DefaultExtension=ProjectFormat.Extension,
                    ShowOverwritePrompt=true,FileTypeChoices=[SaveType]});
                path=file?.TryGetLocalPath();
                if(path==null)return;
                if(File.Exists(path))expected=ProjectFiles.Fingerprint(Engine.Read(path));
            }
            string target=Path.GetFullPath(path);
            var snapshot=project;
            savedHash=await Task.Run(()=>ProjectFiles.Save(target,snapshot,expected));
            location=target;
            owner.RememberBuilding(target,snapshot);
            savedModel=snapshot;dirty=!ReferenceEquals(snapshot,project);
            note=dirty?"Weitere Änderungen noch ungespeichert":"Gespeichert · "+target;
            Rebuild();
            owner.SaveRecovery(dirty?project:null,null,location,savedHash);
        }
        string? savedHash;
        Task ExportStudy()=>ExportStudy(false);
        async Task ExportStudy(bool onlyLoads)
        {
            var computed=result;
            var snapshot=project;
            if(!CanExport || computed==null)return;
            var picked=await owner.StorageProvider.OpenFolderPickerAsync(new(){Title="Ziel für den Ausgabeordner wählen"});
            if(picked.FirstOrDefault()?.TryGetLocalPath() is not string folder)return;
            string path=Path.Combine(folder,"LoopFORGE-Fußboden-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            if(!CanExport || !ReferenceEquals(snapshot,project) || !ReferenceEquals(computed,result))
                throw new InvalidDataException("Projekt geändert. Erneut berechnen.");
            ProjectFiles.CheckRevision(location,savedHash);
            var loads=heatLoads;
            if((onlyLoads || !routed) && loads!=null)await Task.Run(()=>BuildingExport.WriteHeatLoad(loads,path));
            else await Task.Run(()=>BuildingExport.Write(computed,path,snapshot));
            SetNote("Export abgeschlossen · "+path);
        }
        async Task<bool> ConfirmClose()
        {
            bool discard=false;
            bool ok=await Form("Änderungen an der Gebäudestudie",Stack(12,Note("Die Studie enthält ungespeicherte Eingaben."),
                new CheckBox{Content="Änderungen verwerfen"}.ListenChecked(value=>discard=value)),
                ()=>Task.FromResult(true),"Fortfahren");
            if(!ok)return false;
            if(discard){owner.files.Forget();return true;}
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
            return await w.ShowDialog<bool>(owner);
        }

        static TextBox Entry(StackPanel panel,string title,string? text)
        {
            var t=new TextBox{Text=text,FontSize=14};
            panel.Children.Add(Stack(4,T(title,12,Muted),t));
            return t;
        }

        static Func<double> NumberEntry(StackPanel panel,string title,double value)
        {
            // A rounded display must not change imported geometry when editing another field.
            var displayed=value.ToString("G10");
            var field=Entry(panel,title,displayed);
            return ()=>field.Text==displayed && double.IsFinite(value)?value:ParseNumber(field.Text,title);
        }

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

        async Task EditRoom()
        {
            if(Room is not {} r)return;
            var fields=Stack(10);
            var name=Entry(fields,"Raumname",r.Name);
            var preset=RoomDefaults.Presets.SingleOrDefault(x=>x.Id==r.RoomTypeId);
            var choices=RoomDefaults.Presets.ToList();
            var suggested=preset??RoomDefaults.Suggest(r.Name);
            var types=new ComboBox{ItemsSource=choices.Select(x=>x.Display).ToArray(),
                SelectedIndex=suggested==null?-1:choices.IndexOf(suggested),
                PlaceholderText="Raumtyp auswählen",HorizontalAlignment=HorizontalAlignment.Stretch};
            var origin=Note(RoomDefaults.Origin(r));
            fields.Children.Add(origin);
            fields.Children.Add(types);
            var presetActions=Stack(6);
            fields.Children.Add(presetActions);
            fields.Children.Add(Note("Vorlage aus dem Bungalow · keine Normwerte. Ersetzt Solltemperatur, einfachen Luftwechsel und Bodengrenze. Getrennte Luftströme bleiben erhalten."));
            var temp=Entry(fields,"Solltemperatur · °C",r.SetpointC.ToString("R"));
            var inherited=new CheckBox { Content="Raumhöhe aus dem Geschoss übernehmen", IsChecked=r.InheritStoreyHeight };
            fields.Children.Add(inherited);
            var customHeight=Stack(6);
            var height=NumberEntry(customHeight,"Eigene lichte Höhe · m",r.HeightM);
            customHeight.IsVisible=!r.InheritStoreyHeight;
            inherited.IsCheckedChanged+=(_,_)=>customHeight.IsVisible=inherited.IsChecked!=true;
            fields.Children.Add(customHeight);
            var simple=Stack(6);
            fields.Children.Add(simple);
            var ach=Entry(simple,"Effektiver Luftwechsel · 1/h",r.AirChangesPerHour.ToString("R"));
            var extra=r.LoadInputs;
            var detailed=new CheckBox { Content="Getrennte Luftströme statt Luftwechsel", IsChecked=extra?.Air!=null };
            var streams=Stack(6);
            var direct=NumberEntry(streams,"Außenluft ohne Rückgewinnung inkl. Infiltration · m³/h",extra?.Air?.UnrecoveredM3H??0);
            var balanced=NumberEntry(streams,"Separate balancierte Lüftung · m³/h",extra?.Air?.BalancedM3H??0);
            var recovery=NumberEntry(streams,"Wärmerückgewinnung · %",extra?.Air?.RecoveryPercent??0);
            void UpdateAirMode()
            {
                streams.IsVisible=detailed.IsChecked==true;
                simple.IsVisible=!streams.IsVisible;
            }
            UpdateAirMode();
            detailed.IsCheckedChanged+=(_,_)=>UpdateAirMode();
            fields.Children.Add(detailed);
            fields.Children.Add(streams);
            fields.Children.Add(Note("Leer = offen und nicht berücksichtigt. Auch für eine bewusste Null die Quelle oder Begründung angeben.","#945017"));
            var bridge=Entry(fields,"Wärmebrücken gegen Außenluft · W/K",extra?.BridgeWK?.ToString("R"));
            var pickup=Entry(fields,"Zusätzliche Aufheizleistung · W",extra?.PickupW?.ToString("R"));
            bridge.Watermark=pickup.Watermark="Offen";
            var reference=Entry(fields,"Quelle oder Annahme der Zusatzwerte",extra?.Reference);
            RoomLoadInputs? ReadInputs()
            {
                RoomAirFlows? air=detailed.IsChecked==true?new(direct(),balanced(),recovery()):null;
                double? Optional(TextBox field,string label)=>string.IsNullOrWhiteSpace(field.Text)?null:ParseNumber(field.Text,label);
                var values=new RoomLoadInputs(Optional(bridge,"Wärmebrücken"),Optional(pickup,"Aufheizleistung"),reference.Text?.Trim()??"",air);
                if (values is { BridgeWK:null, PickupW:null, Air:null }) return null;
                values.Validate(r.Name);
                return values;
            }
            Func<UnheatedBoundary?> Buffer(string label,UnheatedBoundary? current)
            {
                var value=Entry(fields,label+" · °C (optional)",current?.TemperatureC.ToString("G10"));
                var origin=Entry(fields,"Quelle oder Annahme · "+label,current?.Reference);
                return ()=>string.IsNullOrWhiteSpace(value.Text)&&string.IsNullOrWhiteSpace(origin.Text)
                    ? null:new UnheatedBoundary(ParseNumber(value.Text??"",label),origin.Text?.Trim()??"");
            }
            fields.Children.Add(Note("Unbeheizte Nachbarräume nur für freie Restflächen eintragen. Aufbau von Boden und Dach prüfen. Beide Felder leer lassen für normale Randbedingungen."));
            var above=Buffer("Unbeheizt über der Decke",r.Above);
            var below=Buffer("Unbeheizt unter dem Boden",r.Below);
            var mat=Entry(fields,"Bodenbelag",r.Finish);
            var resist=NumberEntry(fields,"Widerstand Belag · m²K/W",r.FinishM2KW);
            var limit=Entry(fields,"Grenze mittlere Bodenoberfläche · °C",r.SurfaceLimitC.ToString("R"));
            var applyPreset=ButtonFor("Beispielwerte übernehmen",()=>{
                if(types.SelectedIndex<0)return;
                preset=choices[types.SelectedIndex];
                var values=preset.Apply(r,streams.IsVisible);
                temp.Text=values.SetpointC.ToString("R");
                if(!streams.IsVisible)ach.Text=values.AirChangesPerHour.ToString("R");
                limit.Text=values.SurfaceLimitC.ToString("R");
                origin.Text="Beispielannahme übernommen · "+preset.Label;
            });
            presetActions.Children.Add(applyPreset);
            applyPreset.IsEnabled=types.SelectedIndex>=0;
            types.SelectionChanged+=(_,_)=>applyPreset.IsEnabled=types.SelectedIndex>=0;
            var imported=Entry(fields,"Extern ermittelte Auslegungsheizlast · W (optional)",r.ExternalLoad?.Watts.ToString("G10"));
            var source=Entry(fields,"Quelle der externen Heizlast",r.ExternalLoad?.Reference);
            int wallCount=PlanData.Walls.Count(w=>w.RoomId==r.Id||w.AdjacentId==r.Id);
            fields.Children.Add(Note($"{wallCount} Wandsegmente · Öffnungen im Grundriss bearbeiten"));
            await Form("Raumwerte",fields,()=>{
                ReplaceRoom(r with{Name=name.Text??"",RoomTypeId=preset?.Id??r.RoomTypeId,SetpointC=ParseNumber(temp.Text,"Solltemperatur"),HeightM=inherited.IsChecked==true?ActiveLevel.HeightM:height(),InheritStoreyHeight=inherited.IsChecked==true,AirChangesPerHour=streams.IsVisible?r.AirChangesPerHour:ParseNumber(ach.Text,"Luftwechsel"),LoadInputs=ReadInputs(),Above=above(),Below=below(),
                    Finish=mat.Text??"",FinishM2KW=resist(),SurfaceLimitC=ParseNumber(limit.Text,"Oberflächentemperatur"),
                    ExternalLoad=string.IsNullOrWhiteSpace(imported.Text)?null:
                        new(ParseNumber(imported.Text,"Externe Heizlast"),source.Text?.Trim()??"")});
                return Task.FromResult(true);
            });
        }
        void ReplaceRoom(FloorRoom room)=>Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?room:r).ToArray()});

        async Task EditRoomHeating(RadiatorGroup? group)
        {
            if(Room is not {} room)return;
            var groups=room.Heating?.Groups().ToList()??[];
            var old=group?.Input??EmitterInput.From(null);
            var catalog=old.Catalog;
            var fields=Stack(10);
            fields.Children.Add(Note("0 % bedeutet Heizkörper. Bei 100 % mit Heizkörper wird nur die Restlast zugeordnet."));
            var share=NumberEntry(fields,"Heizlastanteil Fußbodenheizung · %",(room.Heating?.FloorShare??1)*100);
            var reserve=NumberEntry(fields,"Zuschlag auf die Raumheizlast · %",(room.Heating?.ReserveFraction??0)*100);
            var remove=new CheckBox{Content="Diese Heizkörperposition entfernen"};
            if(group!=null)fields.Children.Add(remove);
            var computed=routed?result?.Rooms.SingleOrDefault(r=>r.Input.Id==room.Id):null;
            double? need=computed==null?null:RadiatorChoices.Required(computed,group?.Id);
            if(need!=null)fields.Children.Add(Note($"Letzte Auslegung · ohne diese Position {need:N0} W offen. Nach Änderungen neu auslegen."));
            var only=new CheckBox{Content="Passend zur letzten Auslegung · je Stück",IsEnabled=need is >0};
            fields.Children.Add(only);
            var query=Entry(fields,"Katalog durchsuchen · z. B. KERMI Profil-K 22 1000 600",null);
            var options=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch};
            fields.Children.Add(options);
            var count=NumberEntry(fields,"Anzahl gleicher Heizkörper",old.Count);
            var header=new CheckBox{Content="An Heizkörperverteiler anschließen",IsChecked=old.ViaHeader};
            fields.Children.Add(header);
            var id=Entry(fields,"Heizkörpermodell oder Produkt-ID",old.Product);
            var evidence=Entry(fields,"Hersteller und Quellenreferenz",old.Source);
            TextBox Number(string label,double? value)=>Entry(fields,label,value?.ToString("R"));
            var width=Number("Breite je Heizkörper · mm",old.WidthM*1000);
            var height=Number("Höhe · mm",old.HeightM*1000);
            var depth=Number("Tiefe · mm",old.DepthM*1000);
            var watts=Number("Bezugsleistung · W",old.Watts);
            var excess=Number("Mittlere Übertemperatur am Bezugspunkt · K",old.Excess);
            var exponent=Number("Kennlinienexponent",old.Exponent);
            var minimum=Number("Kleinste gültige mittlere Übertemperatur · K",old.Minimum);
            var maximum=Number("Größte gültige mittlere Übertemperatur · K",old.Maximum);
            var resistance=Number("Hydraulischer Widerstand · Pa·s²/m⁶ (optional)",old.Resistance);
            fields.Children.Add(Note("Bei gleichem Vorlauf und Raum-Sollwert gilt der kleinste ausreichende belegte Katalogpunkt bis zum Projektrücklauf. Keine Interpolation. Min. und Max. nur für manuelle arithmetische Kennlinien eintragen."));
            fields.Children.Add(ButtonFor("Herstellerdaten durchsuchen",async()=>await Try(async()=>{
                var docs=CatalogDocuments.List();
                var list=new ComboBox{ItemsSource=docs.Select(d=>d.Title).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
                var pane=Stack(8,list);
                var term=Entry(pane,"Artikelnummer oder Suchtext",null);
                var output=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true};
                list.SelectionChanged+=(_,_)=>output.Text="";
                pane.Children.Add(ButtonFor("Suchen",async()=>await Try(async()=>{
                    if(list.SelectedIndex<0)return;
                    var doc=docs[list.SelectedIndex];
                    var search=term.Text??"";
                    list.IsEnabled=term.IsEnabled=false;
                    try {output.Text=await Task.Run(()=>CatalogDocuments.Search(doc,search));}
                    finally {list.IsEnabled=term.IsEnabled=true;}
                })));
                pane.Children.Add(Note("Originalfelder · bis zu 100 Treffer · keine automatische Übernahme."));
                pane.Children.Add(output);
                await Form("Herstellerdaten",pane,()=>Task.FromResult(true),"Schließen");
            })));
            RadiatorChoices.Choice[] matches=[];
            void Search()
            {
                options.SelectedIndex=-1;
                try
                {
                    matches=RadiatorChoices.Options(model,room,query.Text??"",1,need,only.IsChecked==true).Take(100).ToArray();
                    options.ItemsSource=matches.Select(p=>p.Text).ToArray();
                    options.PlaceholderText=matches.Length>0?"Auswahl · bis zu 100 Treffer":"Keine Treffer im lokalen Katalog";
                }
                catch(Exception e){options.PlaceholderText=e.Message;}
            }
            options.SelectionChanged+=(_,_)=>{
                if(options.SelectedIndex<0 || options.SelectedIndex>=matches.Length)return;
                var choice=matches[options.SelectedIndex].Input;
                catalog=choice.Catalog;
                id.Text=choice.Product;evidence.Text=choice.Source;
                watts.Text=choice.Watts?.ToString("R");excess.Text=choice.Excess?.ToString("R");
                exponent.Text=choice.Exponent?.ToString("R");
                width.Text=(choice.WidthM*1000)?.ToString("G10");height.Text=(choice.HeightM*1000)?.ToString("G10");
                depth.Text=(choice.DepthM*1000)?.ToString("G10");
                minimum.Text=choice.Minimum?.ToString("R");maximum.Text=choice.Maximum?.ToString("R");
                resistance.Text=choice.Resistance?.ToString("R");
            };
            only.IsCheckedChanged+=(_,_)=>Search();
            query.TextChanged+=(_,_)=>Search();
            Search();
            double? Read(TextBox field)=>string.IsNullOrWhiteSpace(field.Text)?null:ParseNumber(field.Text,"Heizkörperwert");
            await Form("Heizflächen je Raum",fields,()=>{
                var quantity=count();
                if(quantity!=Math.Truncate(quantity) || quantity is <1 or >40)throw new InvalidDataException("Ganze Anzahl von 1 bis 40 angeben.");
                double floor=share()/100;
                var entry=new EmitterInput(id.Text,evidence.Text,Read(watts),Read(excess),Read(exponent),Read(minimum),
                    Read(maximum),Read(resistance),(int)quantity,header.IsChecked==true,Read(width)/1000,Read(height)/1000,Read(depth)/1000,catalog);
                var updated=groups.ToList();
                if(group!=null)
                {
                    if(remove.IsChecked==true)updated.Remove(group);
                    else updated[groups.IndexOf(group)]=group with {Input=entry};
                }
                else if(!string.IsNullOrWhiteSpace(id.Text)||!string.IsNullOrWhiteSpace(evidence.Text)||entry.Watts!=null)
                    updated.Add(new(RoomHeating.NextId(updated),entry));
                var heating=RoomHeating.Compose(floor,reserve()/100,updated);
                ReplaceRoom(room with {Heating=heating});
                return Task.FromResult(true);
            });
        }

        async Task RemoveRoom()
        {
            if(Room is not {} r)return;
            await Form("Raum entfernen",Note($"{r.Name} aus dieser Studie entfernen. Die Kreise werden bei der nächsten Berechnung neu erzeugt."),
                ()=>{
                    var plan=PlanData;
                    var walls=plan.Walls.Where(w=>w.RoomId!=r.Id && w.AdjacentId!=r.Id ||
                        w.FromContour && w.AdjacentId!=null).ToArray();
                    var next=model with {Rooms=model.Rooms.Where(x=>x.Id!=r.Id).ToArray(),
                        Partitions=model.Partitions.Where(p=>p.A!=r.Id&&p.B!=r.Id).ToArray(),
                        Plan=plan with {Walls=walls,Openings=plan.Openings.Where(o=>walls.Any(w=>w.Id==o.WallId)).ToArray(),
                            Zones=plan.Zones.Where(z=>z.RoomId!=r.Id).ToArray()}};
                    if(r.Contour!=null)next=next with {Plan=RoomWalls.Rebuild(next)};
                    Change(next);
                    return Task.FromResult(true);},"Entfernen");
        }

        async Task OpenUnderlay()
        {
            var list=await owner.StorageProvider.OpenFilePickerAsync(new(){Title="Grundrissunterlage wählen",
                FileTypeFilter=[new FilePickerFileType("Grundrissunterlage"){Patterns=["*.pdf","*.dxf","*.dwg","*.jpg","*.jpeg","*.png"]}]});
            if(list.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            if(new FileInfo(path).Length>25_000_000)throw new IOException("Unterlage auf höchstens 25 MB verkleinern.");
            var extension=Path.GetExtension(path).ToLowerInvariant();
            string digest=await Task.Run(()=>{
                using var file=File.OpenRead(path);
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
            });
            PlanUnderlay underlay;
            string[] warnings=[];
            if(extension is ".dxf" or ".dwg")
            {
                LoopForge.Exchange.Drawing drawing;
                try { drawing=await Task.Run(()=>LoopForge.Exchange.Drawing.Open(path)); }
                catch(InvalidDataException e) when(e.Message.Contains("$INSUNITS",StringComparison.Ordinal))
                {
                    LoopForge.Exchange.Drawing? scaled=null;
                    var fields=Stack(10,Note("Die Zeichnung hat keine unterstützte Längeneinheit. Bei einheitenlosen Dateien den Umrechnungsfaktor angeben."));
                    var factor=NumberEntry(fields,"Meter pro Zeichnungseinheit",.001);
                    if(!await Form("CAD-Maßstab",fields,async()=>{
                        double value=factor();
                        if(!(value is > 0 and <= 100))throw new InvalidDataException("CAD-Maßstab prüfen.");
                        scaled=await Task.Run(()=>LoopForge.Exchange.Drawing.Open(path,value));
                        return true;
                    }))return;
                    drawing=scaled!;
                }
                var vertices=drawing.Lines.SelectMany(line=>line.Points).ToArray();
                if(vertices.Length>25000)throw new InvalidDataException("Bitte die CAD-Unterlage auf relevante Kurven und höchstens 25.000 Punkte reduzieren.");
                double left=vertices.Min(p=>p.X),top=vertices.Max(p=>p.Y);
                double width=vertices.Max(p=>p.X)-left,height=top-vertices.Min(p=>p.Y);
                underlay=new(Path.GetFileName(path),null,digest,new(0,0),Math.Max(.01,width),Math.Max(.01,height),1,true){
                    Curves=drawing.Lines.Select(line=>line.Points.Select(p=>new Point(p.X-left,top-p.Y)).ToArray()).ToArray()
                };
                warnings=drawing.Warnings;
            }
            else
            {
                int? page=null;
                Bitmap bitmap;
                if(extension==".pdf")
                {
                    byte[] content=await File.ReadAllBytesAsync(path);
                    int count=await Task.Run(()=>PdfPlan.Count(content));
                    if(count<1)throw new InvalidDataException("PDF enthält keine Grundrissseite.");
                    if(count==1)page=1;
                    else
                    {
                        var fields=Stack(10);
                        var number=NumberEntry(fields,$"Seite · 1 bis {count}",1);
                        if(!await Form("Grundrissseite auswählen",fields,()=>{
                            double value=number();
                            if(value<1 || value>count || value!=Math.Truncate(value))
                                throw new InvalidDataException("Gültige Seitennummer eingeben.");
                            page=(int)value;return Task.FromResult(true);
                        }))return;
                    }
                    bitmap=await Task.Run(()=>PdfPlan.Render(content,page!.Value-1));
                }
                else
                {
                    using var file=File.OpenRead(path);
                    bitmap=Bitmap.DecodeToWidth(file,1800);
                }
                using(bitmap)
                using(var data=new MemoryStream())
                {
                    bitmap.Save(data,80);
                    if(data.Length>1_500_000)throw new InvalidDataException("Die Bildunterlage ist zu groß. Bitte die relevante Fläche zuschneiden.");
                    underlay=new(Path.GetFileName(path),page,digest,new(0,0),
                        bitmap.PixelSize.Width,bitmap.PixelSize.Height,14.0/bitmap.PixelSize.Width,false){Image=data.ToArray()};
                }
            }
            Change(model with {Underlay=underlay});
            viewport.Fit();
            if(!underlay.Calibrated)StartDraw("scale");
            else SetNote(warnings.Length==0?"CAD-Unterlage in Metern geladen. Maßstab im Grundriss prüfen.":
                "CAD-Unterlage geladen. Einige Elemente wurden ausgelassen. "+string.Join(" ",warnings),warnings.Length!=0);
        }

        void StartDraw(string action)
        {
            if(action=="scale" && reference==null){SetNote("Zuerst eine Unterlage laden.",true);return;}
            if(action!="scale" && reference?.Source.Calibrated==false)
            {SetNote("Bitte zuerst den Maßstab der Unterlage setzen.",true);return;}
            if((action is "panel" or "wall" or "reshape" or "partition" or "perimeter" or "exclusion") && Room==null)
            {SetNote("Zuerst einen Raum im Grundriss auswählen.",true);return;}
            CancelDrawing();draw=action;
            if(view!=SurfacesView)view=PlanView;
            geometryMode=0;
            note=action switch {
                "scale"=>"Ersten Punkt einer horizontalen oder vertikalen Maßlinie wählen.",
                "manifold"=>"Verteilerposition im Grundriss anklicken.",
                "wall"=>"Anfang und Ende einer zusätzlichen Wand wählen.",
                "partition"=>"Anfang und Ende der Teilwand im aktiven Raum wählen.",
                "window" or "door" or "passage"=>"Erste Kante auf einer Wand wählen. Die zweite bleibt an derselben Wand.",
                "room" or "reshape"=>"Raumecken der Reihe nach wählen. Startpunkt, Enter oder „Kontur schließen“ beendet die Kontur.",
                "panel" or "perimeter" or "corridor" or "exclusion"=>"Zonenecken rechtwinklig anklicken. Startpunkt oder Enter zum Schließen.",
                _=>"Gegenüberliegende Raumecken wählen."};
            Rebuild();
        }

        async Task PlanClick(Point p)
        {
            if(IsPolygonTool)
            {
                if(contourPoints.Count>=3 && p==contourPoints[0]){await FinishSketch();return;}
                if(contourPoints.Contains(p))throw new InvalidDataException("Diesen Eckpunkt gibt es bereits.");
                if(contourPoints.Count==100)throw new InvalidDataException("Kontur auf höchstens 100 Eckpunkte begrenzen.");
                contourPoints.Add(p);
                note=$"{contourPoints.Count} Eckpunkte · Startpunkt oder Enter zum Schließen";
                Rebuild();return;
            }
            if(draw=="manifold"){draw=null;Change(model with {Manifold=p});return;}
            if(first is not {} a){first=p;note="Zweiten Punkt wählen · Esc bricht ab.";Rebuild();return;}
            var mode=draw;first=null;draw=null;
            if(mode=="scale" && reference?.Source is {} image)
            {
                double measured=Math.Sqrt(Math.Pow(p.X-a.X,2)+Math.Pow(p.Y-a.Y,2));
                if(measured<.01){SetNote("Zwei unterschiedliche Punkte wählen.",true);return;}
                var fields=Stack(12);
                var length=NumberEntry(fields,"Tatsächliche Länge dieser Strecke · m",1);
                await Form("Maßstab der Unterlage",fields,()=>{
                    var factor=length()/measured;
                    if(!(factor is >= .001 and <= 100))throw new InvalidDataException("Streckenlänge prüfen.");
                    var scaled=image with {Scale=image.Scale*factor,Calibrated=true,
                        Origin=new(a.X+(image.Origin.X-a.X)*factor,a.Y+(image.Origin.Y-a.Y)*factor)};
                    Change(model with {Underlay=scaled});
                    viewport.Fit();return Task.FromResult(true);
                });
                note=model.Underlay?.Calibrated==true?"Unterlage skaliert. Raum zeichnen oder weitere Eingaben ergänzen.":"Maßstab noch offen.";
                Rebuild();return;
            }
            if(mode is "wall" or "partition" && Room is {} wall)
            {
                await EditWall(wall,a,p,partition:mode=="partition");Rebuild();return;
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
