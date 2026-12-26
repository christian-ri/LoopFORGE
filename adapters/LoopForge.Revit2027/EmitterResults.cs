using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed partial class EmitterWindow
{
    void BuildTree()
    {
        tree.Items.Clear();
        TreeViewItem Item(string icon,string title,bool bold=false)
        {
            var line=new StackPanel{Orientation=Orientation.Horizontal};
            line.Children.Add(new Image{Source=RibbonIcons.Render(icon,16,false),Height=16,Width=16,Margin=new(0,0,8,0)});
            line.Children.Add(Text(title,13,bold));
            return new TreeViewItem{Header=line,IsExpanded=true,Padding=new(4,3,4,3)};
        }
        var root=Item("building",Project.Name,true);tree.Items.Add(root);
        for(int i=0;i<Project.Rooms.Length;i++)
        {
            var n=i;var room=Project.Rooms[n];
            var value=study?.Rooms.Single(r=>r.Input.Id==room.Id);
            var node=Item("rooms",room.Name+(value==null?"":$"  ·  {value.DesignLoadW:N0} W"),true);
            root.Items.Add(node);node.IsSelected=i==index;
            node.Selected+=async(_,e)=>{
                if(updating||busy)return;
                var group=(e.OriginalSource as TreeViewItem)?.Tag as RadiatorGroup;
                await Run(async()=>{
                    if(index!=n)
                    {
                        try {Commit();} catch {BuildTree();throw;}
                        index=n;ShowRoom();
                        if(study==null)await Recalculate();
                    }
                    if(group!=null)await Edit(group);
                });
            };
            foreach(var group in room.Heating?.Groups()??[])
            {
                var item=Item("radiator",$"{group.Input.Count} × {group.Input.Product??"Heizkörper"}");
                item.Tag=group;node.Items.Add(item);
            }
            foreach(var loop in value?.Runs??[])
                node.Items.Add(Item("coil",$"Kreis {loop.Id.Split('-').Last()} · {loop.LengthM:N1} m · {loop.UsefulW:N0} W"));
            if(n!=index)node.IsExpanded=false;
        }
    }

    void ShowResults()
    {
        results.Children.Clear();
        var value=Result;
        if(value!=null)
        {
            var stats=new WrapPanel{Margin=new(0,8,0,8)};
            void Metric(string title,double watts)
            {
                var cell=new StackPanel{Width=142,Margin=new(0,0,6,6)};
                cell.Children.Add(Text(title,12));
                var number=Text($"{watts:N0} W",18,true);number.Foreground=petrol;
                cell.Children.Add(number);stats.Children.Add(cell);
            }
            Metric("Heizlast",value.DesignLoadW);Metric("Ziel inkl. Zuschlag",value.EmitterTargetW);
            Metric("FBH angerechnet",value.FloorCreditedW);Metric("Rest für Heizkörper",value.RadiatorTargetW);
            results.Children.Add(stats);
            results.Children.Add(Text($"FBH · Ziel {value.FloorTargetW:N0} W   /   verfügbar {value.AvailableW:N0} W   /   {value.Runs.Length} Kreise",14,true));
            if(value.UnroutedM2>0)results.Children.Add(Text($"{value.UnroutedM2:N1} m² ohne zulässigen Kreis · "+
                (Current.Exchange==null || Current.SurfaceCharacteristics==null
                    ?"In Desktop Systemkennlinie, Oberflächenwerte und Einbaubedingungen ergänzen."
                    :"Einbaubedingungen, Verlegung und Temperaturgrenzen prüfen.")));
            var balance=Text($"Nach Heizkörpern offen: {value.DeficitW:N0} W    ·    Kapazität über Ziel: {Math.Max(0,value.CombinedReserveW):N0} W",15,true);
            balance.Foreground=value.DeficitW>0?Brushes.Firebrick:petrol;results.Children.Add(balance);
        }
        else results.Children.Add(Text("Für Heizlast, FBH-Leistung und Restbedarf Auslegung aktualisieren."));
        results.Children.Add(Action("+ Heizkörper hinzufügen",()=>Edit(null),true));
        foreach(var group in Current.Heating?.Groups()??[])
        {
            var duty=value?.HeatingResult?.Duties.SingleOrDefault(x=>x.Id==group.Id);
            var p=group.Input;
            var box=new StackPanel();
            box.Children.Add(Text($"{p.Count} × {p.Product??"Heizkörper"}    ·    "+(p.ViaHeader?"Verteiler":"Direkt"),14,true));
            box.Children.Add(Text($"{p.WidthM*1000:0} × {p.HeightM*1000:0} × {p.DepthM*1000:0} mm    ·    "+
                (duty?.CapacityW is double watts?$"{watts:N0} W gesamt · {duty.FlowM3S*3600000:N1} l/h":"Leistung offen")));
            if(duty?.LoadW is double load)
                box.Children.Add(Text($"Bedarf {duty.RequestedW:N1} W · Auslegung {load:N1} W · Rücklauf {duty.ReturnC?.ToString("N1")??"–"} °C",12));
            if(duty?.Issue!=null)box.Children.Add(Text(duty.Issue,12));
            var actions=new WrapPanel();
            actions.Children.Add(Action("Bearbeiten",()=>Edit(group)));
            actions.Children.Add(Action("Entfernen",async()=>{
                Commit();
                Replace(Current.Heating!.Groups().Where(x=>x.Id!=group.Id).ToArray());
                await Recalculate();
            }));
            box.Children.Add(actions);
            results.Children.Add(new Border{Child=box,Margin=new(0,5,8,0),Padding=new(9),BorderThickness=new(1),BorderBrush=Brushes.LightGray});
        }
        foreach(var loop in value?.Runs??[])
            results.Children.Add(Text($"Kreis {loop.Id.Split('-').Last()}   ·   {loop.UsefulW:N0} W   ·   Rücklauf {loop.SurfaceCalculation?.Point.Water.ReturnK-273.15:N1} °C   ·   {loop.LengthM:N1} m   ·   {loop.DesignFlowM3S*3600000:N1} l/h   ·   {loop.PipeDropPa/1000:N2} kPa"));
    }
}
