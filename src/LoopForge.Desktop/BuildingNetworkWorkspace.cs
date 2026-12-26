using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        NetworkView networkView;
        string? branchId,componentId;
        bool initialState;
        Vector graphOffset;
        BuildingNetworkCanvas? networkCanvas;

        Control HydraulicWorkspace()
        {
            networkCanvas=null;
            if(result?.DistributionStudy==null)
                return owner.inspectorHidden?new ScrollViewer{Content=BalanceScheduleWithAccess()}:WithInspector(GeometryPane(),BalanceScheduleWithAccess());

            var graph=new BuildingGraph(result);
            var budget=graph.Budget;
            var path=budget.Paths.SingleOrDefault(p=>p.BranchId==branchId)??budget.Critical;
            bool compare=networkView==NetworkView.Comparison;
            var state=initialState && graph.Before!=null && !compare?graph.Before:graph.After;
            if(componentId==null || !state.Details.ContainsKey(componentId))componentId=path.BranchId+"-load";
            var detail=state.Details[componentId];
            var edges=graph.Network.Links.ToDictionary(x=>x.Id);
            bool Contains(DistributionPath p,string key)=>p.Edges.Any(id=>id==key || edges[id].To==key);
            void SelectItem(string key,bool reset=false)
            {
                if(!state.Details.ContainsKey(key))return;
                var target=Contains(path,key)?path:budget.Paths.First(p=>Contains(p,key));
                branchId=target.BranchId;roomId=target.RoomId;componentId=key;
                if(reset)graphOffset=default;
                owner.inspectorHidden=false;
                Rebuild();
            }
            var tabs=new WrapPanel();
            void Tab(string label,NetworkView mode)
            {
                var tab=StudioAction(label,()=>{
                    networkView=mode;graphOffset=default;
                    if(mode==NetworkView.Critical)SelectItem(budget.Critical.BranchId+"-load");
                    else Rebuild();
                },networkView==mode);
                tab.Margin=new Thickness(0,0,5,5);
                tab.Padding=new Thickness(10,7);
                tabs.Children.Add(tab);
            }
            Tab("Schema",NetworkView.Schematic);
            Tab("Grundriss",NetworkView.Plan);
            Tab("Kritischer Pfad",NetworkView.Critical);
            Tab("Druckverlauf",NetworkView.Pressure);
            Tab("Temperatur & Leistung",NetworkView.Heat);
            Tab("Vorher / Nachher",NetworkView.Comparison);

            var rooms=result.Rooms.ToDictionary(r=>r.Input.Id,r=>r.Input.Name);
            var choose=new ComboBox{ItemsSource=budget.Paths.Select(p=>p.BranchId+" · "+rooms[p.RoomId]).ToArray(),
                SelectedIndex=Array.IndexOf(budget.Paths,path),HorizontalAlignment=HorizontalAlignment.Stretch};
            choose.SelectionChanged+=(_,_)=>{
                if(choose.SelectedIndex>=0 && budget.Paths[choose.SelectedIndex]!=path)
                    SelectItem(budget.Paths[choose.SelectedIndex].BranchId+"-load",true);
            };
            var toggle=StudioAction(initialState&&!compare?"Vorher":"Nachher",()=>{initialState=!initialState;Rebuild();});
            toggle.IsEnabled=!compare && graph.Before!=null;
            ToolTip.SetTip(toggle,graph.Before==null?"Ausgangslösung fehlt":"Zwischen Ausgangslage und Abgleich wechseln");
            var tools=GridOf("*,8,Auto,8,Auto",choose,new Border(),compare?new Border():toggle,new Border(),
                StudioAction("Anlage und Längen",()=>_=Try(EditDistribution)));
            var critical=budget.Critical;
            string hint=networkView switch {
                NetworkView.Schematic=>"Komponente oder Knoten wählen · Rot Vorlauf, Blau Rücklauf. Δp als Betrag, Details mit Vorzeichen.",
                NetworkView.Plan=>"Leitung anklicken · Kreiswerte in l/h. Heizkörper erscheinen als Summe je Raum. Die Anschlusspositionen sind offen.",
                NetworkView.Critical=>$"Maßgebend {critical.BranchId} · {critical.RequiredPa/1000:N2} kPa. Pumpe bei Gesamt-Soll {budget.PumpGainPa/1000:N2} kPa. Größtes belegtes Kv, ohne zusätzliche Regelreserve.",
                NetworkView.Pressure=>"In Fließrichtung ab Pumpeneintritt · Δp je Bauteil in kPa unter der Kurve. Punkte und Abschnitte anklicken.",
                NetworkView.Heat=>"Austrittstemperatur und Leistung ans Wasser · negative Werte sind Entnahmen. Rechenwerte, keine Messung.",
                _=>"Volumenstrom je Verbraucher · Balken auswählen, um die Einstellung zu prüfen."
            };
            var status=Stack(6,tools,Note(hint));
            if(state.Delivery is {} point)
            {
                var deficit=point.Rooms.Sum(r=>r.DeficitW);
                status.Children.Add(Note($"Am Betriebspunkt · {point.HeatW:N1} W · Rücklauf {point.MixedReturnC:N2} °C · Fehlleistung {deficit:N2} W · Überschuss {point.ExcessW:N2} W",deficit>1e-5?"#A53E20":Blue));
            }
            else status.Children.Add(Note("Entnahmen vorgegeben · "+state.DeliveryIssue,"#945017"));
            bool missed=state.Solution.MaxRelativeError>graph.Network.TargetTolerance;
            if(state.Heat.Status!=Status.FEASIBLE || missed)
            {
                var warning=state.Heat.Diagnostics.FirstOrDefault();
                string message=warning!=null?BuildingCalculation.HeatWarning(warning,graph.Study with {Heat=state.Heat})+" ":"";
                status.Children.Add(Note(message+(missed?"Volumenstrom außerhalb der Toleranz.":""),"#A53E20"));
            }
            Control center;
            if(networkView==NetworkView.Plan)
            {
                var plan=new FloorStudyPlan(result,path.RoomId,reference,true,viewport){
                    HydraulicPath=path,HydraulicFlows=state.Solution.Links.ToDictionary(f=>f.Id),
                    SelectedComponent=componentId,SelectComponent=id=>SelectItem(id)};
                plan.SelectRoom=id=>{
                    var choices=budget.Paths.Where(p=>p.RoomId==id).ToArray();
                    if(choices.Length>0)SelectItem(choices[(Array.IndexOf(choices,path)+1)%choices.Length].BranchId+"-load");
                };
                center=plan;
            }
            else
            {
                var canvas=networkCanvas=new BuildingNetworkCanvas(graph,state,path,networkView,componentId);
                var scroll=new ScrollViewer{Content=networkCanvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
                var saved=graphOffset;
                scroll.Loaded+=(_,_)=>{
                    double offset=saved.Y;
                    if(canvas.FocusY<offset+34 || canvas.FocusY>offset+scroll.Viewport.Height-34)
                        offset=Math.Max(0,canvas.FocusY-scroll.Viewport.Height/2);
                    scroll.Offset=new Vector(saved.X,offset);
                };
                networkCanvas.Pick=id=>{graphOffset=scroll.Offset;SelectItem(id);};
                center=scroll;
            }
            var inspector=Stack(9);
            if(networkView==NetworkView.Critical)
            {
                inspector.Children.Add(T("Druckbedarf · "+path.BranchId,16,Ink,true));
                inspector.Children.Add(Note($"HYD-010 · Σ Δp = {path.RequiredPa/1000:N2} kPa · größtes Kv je Ventil",Blue));
                inspector.Children.Add(Note($"Verfügbar {budget.PumpGainPa/1000:N2} kPa bei {budget.Segments.Single(s=>s.Id=="pump").FlowM3S*3600000:N1} l/h"));
                inspector.Children.Add(Note($"Differenz bei Soll · {(budget.PumpGainPa-path.RequiredPa)/1000:N3} kPa vor Regelreserve"));
                foreach(string id in path.Edges.Skip(1))
                {
                    var item=budget.Segments.Single(s=>s.Id==id);
                    var button=StudioAction("",()=>SelectItem(id),componentId==id);
                    button.HorizontalAlignment=button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    button.Padding=new(7,4);
                    var color=componentId==id?"#FFFFFF":Ink;
                    button.Content=GridOf("*,70,69",T(id,12,color),T($"{item.FlowM3S*3600000:N1} l/h",11,color),
                        T($"{item.DropPa/1000:N3} kPa",11,color,true));
                    ToolTip.SetTip(button,id);
                    inspector.Children.Add(button);
                }
            }
            inspector.Children.Add(Stack(9,T(detail.Title,18,Ink,true),Note(detail.Id,Blue),
                Box(Stack(6,T("Betriebspunkt",12,Muted),Note(detail.Value,Ink)),StudioTint,10,false),
                Note(detail.Rules,Blue),Note(detail.Formula,Ink),T("Eingangswerte",14,Ink,true)));
            foreach(string input in detail.Inputs)inspector.Children.Add(Note(input));
            if(graph.Before!=null && graph.Network.Links.Any(e=>e.Id==detail.Id))
            {
                inspector.Children.Add(T("Vorher / Nachher",14,Ink,true));
                inspector.Children.Add(Note(graph.Before.Details[detail.Id].Value+" → "+graph.After.Details[detail.Id].Value));
                var valveId=path.BranchId+"-valve";
                inspector.Children.Add(Note("Strangventil · "+graph.Before.Solution.Links.Single(f=>f.Id==valveId).Setting+
                    " → "+graph.After.Solution.Links.Single(f=>f.Id==valveId).Setting));
            }
            var ids=state.Details.Keys.Order(StringComparer.Ordinal).ToList();
            var select=new ComboBox{ItemsSource=ids.Select(id=>id+" · "+state.Details[id].Title).ToArray(),
                SelectedIndex=ids.IndexOf(componentId),HorizontalAlignment=HorizontalAlignment.Stretch};
            select.SelectionChanged+=(_,_)=>{
                if(select.SelectedIndex>=0 && ids[select.SelectedIndex]!=componentId)
                    SelectItem(ids[select.SelectedIndex],true);
            };
            inspector.Children.Add(Stack(5,Note("Knoten oder Bauteil auswählen"),select));
            inspector.Children.Add(Note("Quelle · "+graph.Network.Origin));
            inspector.Children.Add(StudioAction("Zum Raum",()=>{view=RoomView;Select(path.RoomId);}));
            inspector.Children.Add(StudioAction("Abgleich und Varianten",()=>Navigate(OptimizeView)));
            var header=Stack(4,tabs,Box(status,pad:10));
            header.Margin=new(0,0,0,8);
            return WithInspector(Vertical("Auto,*",header,Box(center,pad:2)),inspector);
        }

        Control BalanceScheduleWithAccess()
        {
            var panel=Stack(10,BalanceSchedule());
            panel.Children.Add(StudioAction("Heizflächen öffnen",()=>Navigate(SurfacesView)));
            return panel;
        }
    }
}
