using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    static double ParseNumber(string? text,string label)
    {
        if(double.TryParse(text?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double v) && double.IsFinite(v))return v;
        throw new FormatException("Zahl prüfen · "+label);
    }

    Control Inspector()
    {
        var n=Model.Network;
        var link=n.Links.FirstOrDefault(e=>e.Id==selected);
        var node=n.Nodes.FirstOrDefault(v=>v.Id==selected);
        var box=Stack(12);
        var fields=Stack(9);
        var changes=new List<Func<bool>>();
        void Changed()
        {
            if(commitInputs==null || !box.IsLoaded)return;
            pending=changes.Any(check=>check());
            Refresh();
            Tell(pending?"Eingabe übernehmen oder mit Esc verwerfen.":"Eigenschaften unverändert.");
        }
        TextBox Input(string label,string? text,StackPanel? parent=null)
        {
            var t=new TextBox {Text=text,FontSize=13,MinHeight=32,Padding=new(8,5)};
            (parent??fields).Children.Add(Stack(4,T(label,12,Muted),t));
            changes.Add(()=>t.Text!=text);
            t.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Changed();};
            return t;
        }
        Func<double> Number(string label,double v,StackPanel? parent=null)
        {
            var t=Input(label,v.ToString("G14"),parent);
            return ()=>t.Text==v.ToString("G14")?v:ParseNumber(t.Text,label);
        }
        Func<double?> Optional(string label,double? v)
        {
            var t=Input(label,v?.ToString("G14")??"");
            return ()=>string.IsNullOrWhiteSpace(t.Text)?null:t.Text==v?.ToString("G14")?v:ParseNumber(t.Text,label);
        }
        ComboBox PickOne(string label,string[] options,string active,StackPanel parent)
        {
            var combo=new ComboBox{ItemsSource=options,SelectedItem=active,FontSize=13,
                HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=210};
            changes.Add(()=>combo.SelectedItem is string id && id!=active);
            combo.SelectionChanged+=(_,_)=>Changed();
            parent.Children.Add(Stack(4,T(label,12,Muted),combo));
            return combo;
        }
        void AddCommit(Func<Project> derive)
        {
            commitInputs=async()=>{
                try {await Change(derive(),selected);}
                catch(EngineeringException ex){Tell(Describe(ex),true);}
            };
            var apply=ButtonFor("Übernehmen",async()=>await Guard(commitInputs!),true);
            var reset=ButtonFor("Verwerfen",()=>Section(0));
            box.Children.Add(fields);
            box.Children.Add(Row(apply,reset));
            if(Model.AcceptedDiameterM!=null)box.Children.Add(Note("Änderungen setzen die gewählte Rohrvariante zurück."));
        }
        if(node!=null)
        {
            var edges=n.Links.Where(l=>l.From==node.Id||l.To==node.Id).ToArray();
            box.Children.Add(Overline(edges.Length==1?"OFFENER ANSCHLUSS":edges.Length>2?"ABZWEIG":"ANSCHLUSS"));
            box.Children.Add(T("Knoten   /   "+node.Id,18,Ink,true));
            if(current?.Result is {} result)
                box.Children.Add(T($"{result.Hydraulic.Result.Nodes.Single(s=>s.Id==node.Id).PressurePa/1000:N2} kPa",16,Blue,true));
            var elevation=Number("Höhe · m",node.ElevationM);
            var datum=new CheckBox{Content="Druckreferenz",IsChecked=node.Id==n.ReferenceNode,IsEnabled=node.Id!=n.ReferenceNode};
            datum.IsCheckedChanged+=(_,_)=>Changed();
            changes.Add(()=>datum.IsChecked!=(node.Id==n.ReferenceNode));
            fields.Children.Add(datum);
            AddCommit(()=>Drafts.Prepare(Model with { Network=n with {ReferenceNode=datum.IsChecked==true?node.Id:n.ReferenceNode,
                Nodes=n.Nodes.Select(v=>v.Id==node.Id?node with {ElevationM=elevation()}:v).ToArray()},AcceptedDiameterM=null }));
            box.Children.Add(Overline("ANGESCHLOSSEN"));
            foreach(var e in edges)
            {
                var pick=ButtonFor(Kind(e)+"   /   "+e.Id,()=>Select(e.Id,true));
                if(edges.Length==1){box.Children.Add(pick);continue;}
                var detach=ButtonFor("Lösen",async()=>{
                    if(!Ready())return;
                    await Guard(async()=>{
                        var loose=Drafts.Detach(Model,e.Id,node.Id);
                        await Change(loose,loose.Network.Nodes[^1].Id);
                    });
                });
                box.Children.Add(GridOf("*,Auto",pick,detach));
            }
            box.Children.Add(Note("Offene Anschlüsse zum Verbinden auf einen anderen Knoten ziehen. Die Höhe des Zielknotens wird übernommen."));
            return box;
        }
        if(link==null)
        {
            box.Children.Add(Overline("PROJEKT"));
            box.Children.Add(T("Netzeinstellungen",18,Ink,true));
            if(n.Links.Length==0)
            {
                box.Children.Add(Box(Stack(6,T("So geht’s",14,Blue,true),
                    Note("1   Bauteil oben wählen.\n2   Start und Ende anklicken.\n3   Weitere Bauteile an die offenen Kreise anschließen.")),"#EDF7F8",12,false));
            }
            var name=Input("Projektname",n.Name);name.MaxLength=120;
            var tolerance=Optional("Zieltoleranz · %",n.TargetTolerance*100);
            var density=Number("Dichte · kg/m³",n.Fluid.DensityKgM3);
            var viscosity=Number("Dynamische Viskosität · Pa·s",n.Fluid.ViscosityPaS);
            var capacity=Number("Wärmekapazität · J/(kg·K)",n.Fluid.HeatCapacityJKgK);
            AddCommit(()=>{
                if(string.IsNullOrWhiteSpace(name.Text))throw new InvalidDataException("Bitte einen Projektnamen eingeben.");
                double? limit=tolerance();
                if(limit is <0 or >=100)throw new FormatException("Die Toleranz muss zwischen 0 und unter 100 % liegen.");
                return Drafts.Prepare(Model with {Network=n with {Name=name.Text.Trim(),TargetTolerance=limit/100,
                    Fluid=new(density(),viscosity(),capacity())},AcceptedDiameterM=null});
            });
            box.Children.Add(Note("Zeichenpositionen ändern keine Rohrlängen. Zum Verschieben das Symbol oder den Knoten ziehen. Auf freier Fläche schwenken, mit dem Mausrad zoomen."));
            return box;
        }
        var resultFlow=current?.Result?.Hydraulic.Result.Links.Single(f=>f.Id==link.Id);
        var heat=current?.Result?.Heat.Links.FirstOrDefault(t=>t.Id==link.Id);
        var delete=IconButton("M2 5H22M9 5V2H15V5M5 5L6 22H18L19 5M10 9V18M14 9V18","Bauteil löschen",async()=>{
            if(Ready())await Guard(RemoveSelected);
        });
        var caption=T($"{Kind(link)}   /   {link.Id}",17,Ink,true);ToolTip.SetTip(caption,link.Id);
        box.Children.Add(GridOf("*,Auto",caption,delete));
        if(resultFlow is {} f)
        {
            var values=Stack(6,GridOf("*,*",T($"{f.FlowM3S*3.6e6:N1} l/h",15,Blue,true),T($"{f.DropPa/1000:N2} kPa",14,Ink,true)),
                GridOf("*,*",T("Volumenstrom",12,Muted),T("Druckverlust",12,Muted)));
            if(heat!=null)values.Children.Add(T($"{heat.InletK-273.15:N1} → {heat.OutletK-273.15:N1} °C    ·    {heat.HeatAddedW:N0} W",13,Ink,true));
            if(f.Setting!=null)values.Children.Add(T("Berechnet   "+f.Setting,13,Blue,true));
            if(f.VelocityMS!=null)values.Children.Add(T($"{f.VelocityMS:N2} m/s   ·   Re {f.Reynolds:N0}",13,Muted));
            if(run.Input.Links.Single(l=>l.Id==link.Id) is Pipe pipe && link is Pipe raw && raw.DiameterM!=pipe.DiameterM)
                values.Children.Add(T($"Aktive Variante   {pipe.DiameterM*1000:G4} mm",13,Blue,true));
            if(run.Coverage.FirstOrDefault(c=>c.Emitter==link.Id) is {} c)
                values.Children.Add(Note(c.Product==null?"Produktleistung ungeprüft":$"{c.Room}   /   {c.Product}\nVerfügbar   {c.AvailableW:N1} W\nFehlleistung   {c.UnmetW:N1} W"));
            box.Children.Add(Box(values,"#EFF6F8",12,false));
        }
        else box.Children.Add(Note("Entwurf · Berechnung ausstehend","#8E4B16"));
        var endpoints=Stack(0);var target=Stack(0);
        string[] ids=n.Nodes.Select(v=>v.Id).ToArray();
        var from=PickOne("Von",ids,link.From,endpoints);var to=PickOne("Nach",ids,link.To,target);
        var swap=IconButton("M2 8H21L16 3M22 16H3L8 21","Anschlüsse tauschen",()=>{
            (from.SelectedItem,to.SelectedItem)=(to.SelectedItem,from.SelectedItem);
        });
        swap.Margin=new(3,18,3,0);swap.Padding=new(6,7);
        fields.Children.Add(GridOf("*,Auto,*",endpoints,swap,target));
        Func<Link> update;
        var extra=Stack(9);
        switch(link)
        {
            case Pipe p:
                var length=Number("Länge · m",p.LengthM);
                var bore=Number("Innendurchmesser · mm",p.DiameterM*1000);
                var roughness=Number("Rauheit · mm",p.RoughnessM*1000,extra);
                var local=Number("Einzelwiderstände · Σζ",p.LocalK,extra);
                if(p.Geometry is {} geo)fields.Children.Add(Note($"Längenquelle · {geo.Drawing} / {geo.Layer} / {geo.SourceId}"));
                update=()=>p with {LengthM=length(),DiameterM=bore()/1000,RoughnessM=roughness()/1000,LocalK=local(),
                    Geometry=Math.Abs(length()-p.LengthM)<1e-8?p.Geometry:null};break;
            case Emitter e:
                var imposed=Model.Scenario?.Loads?.Any(l=>l.Emitter==e.Id)==true;
                if(imposed)fields.Children.Add(Note("Heizlast aus dem Szenario"));
                var load=imposed?null:Optional("Heizlast · W",e.Design?.LoadW);
                var delta=Optional("Spreizung · K",e.Design?.DeltaK);
                var resistance=Number("Widerstand · Pa·s²/m⁶",e.ResistancePaS2M6,extra);
                update=()=>{
                    var q=load==null?e.Design?.LoadW:load();var dt=delta();
                    if(q.HasValue!=dt.HasValue)throw new FormatException("Heizlast und Spreizung zusammen angeben.");
                    return e with {ResistancePaS2M6=resistance(),Design=q==null?null:new(q.Value,dt!.Value)};
                };break;
            case Pump p:
                var speed=Number("Drehzahl · %",p.Speed*100);
                var head=Number("Nullförderdruck · kPa",p.ShutoffPa/1000);
                var curve=Number("Kennlinienbeiwert · Pa·s²/m⁶",p.CurvePaS2M6,extra);
                var efficiency=Optional("Wirkungsgrad · % (optional)",p.Efficiency*100);
                update=()=>p with {Speed=speed()/100,ShutoffPa=head()*1000,CurvePaS2M6=curve(),Efficiency=efficiency()/100};break;
            case Source src:
                var temp=Optional("Vorlauf · °C",src.SupplyK-273.15);
                var power=Optional("Leistungsgrenze · W (optional)",src.CapacityW);
                var coeff=Number("Widerstand · Pa·s²/m⁶",src.ResistancePaS2M6,extra);
                update=()=>src with {SupplyK=temp()+273.15,CapacityW=power(),ResistancePaS2M6=coeff()};break;
            case Valve v:
                var preset=PickOne("Ausgangsstellung",v.Settings.Select(x=>x.Name).ToArray(),v.Selected,fields);
                var kv=v.Settings.Select(s=>Number(s.Name+"   ·   Kv in m³/h",s.KvM3H,extra)).ToArray();
                update=()=>v with {Selected=(string)preset.SelectedItem!,Settings=v.Settings.Select((s,i)=>s with {KvM3H=kv[i]()} ).ToArray()};break;
            default:throw new InvalidDataException();
        }
        fields.Children.Add(new Expander{Header="Kennwerte",Content=extra,HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new(10,8)});
        AddCommit(()=>{
            var a=(string)from.SelectedItem!;var b=(string)to.SelectedItem!;
            if(a==b)throw new FormatException("Ein Bauteil braucht zwei unterschiedliche Knoten.");
            var changed=update() with {From=a,To=b};
            return Drafts.Replace(Model,changed);
        });
        if(link is Pipe {Geometry:null,Bim:null} tube)
        {
            var operation=new ComboBox{ItemsSource=new[]{"Abzweig setzen","Ventil einsetzen","Pumpe einsetzen","Heizkörper einsetzen","Erzeuger einsetzen"},
                SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,FontSize=13};
            var split=ButtonFor("Teilen",async()=>{
                if(!Ready())return;
                await Guard(async()=>{
                    PartKind?[] insert=[null,PartKind.Valve,PartKind.Pump,PartKind.Emitter,PartKind.Source];
                    var p=Drafts.Split(Model,tube.Id,insert[operation.SelectedIndex]);
                    await Change(p,operation.SelectedIndex==0?p.Network.Nodes[^1].Id:p.Network.Links[^1].Id);
                    if(ReferenceEquals(Model,p) && canvas is {} plot)
                    {
                        camera.Center=p.Layout!.Center(p.Network.Links.First(l=>l.Id==tube.Id));
                        camera.AutoFit=false;camera.Scale=Math.Max(2,camera.Scale);plot.InvalidateVisual();
                    }
                });
            });
            split.Margin=new(6,0,0,0);split.Padding=new(9,8);
            box.Children.Add(Stack(6,Overline("ROHR TEILEN"),GridOf("*,Auto",operation,split),
                Note("Die Leitung wird in zwei gleich lange Abschnitte geteilt.")));
        }
        if(link.Bim!=null)box.Children.Add(Note(link.Bim.Element));
        if(link.Bim is {Version:{} revision,LinkInstance:null} host)
            box.Children.Add(ButtonFor("Revit-Auswahl speichern",async()=>await Guard(async()=>
            {
                var file=await StorageProvider.SaveFilePickerAsync(new(){SuggestedFileName="selection.json",DefaultExtension="json"});
                if(file?.TryGetLocalPath() is string path)Engine.WriteNew(path,JsonSerializer.Serialize(
                    new Highlight(host.Document,host.Element,revision),Engine.Json));
            })));
        return box;
    }

    async Task RemoveSelected()
    {
        if(Model.Network.Links.FirstOrDefault(l=>l.Id==selected) is not {} link)return;
        var next=Drafts.Remove(Model,link.Id);
        await Change(next,null);
        if(Model==next)Tell(link.Id+" entfernt. Mit „Rückgängig“ wiederherstellen.");
    }
}
