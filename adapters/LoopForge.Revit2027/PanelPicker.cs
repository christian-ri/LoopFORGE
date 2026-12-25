using System.Windows;
using System.Windows.Controls;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed class PanelPicker : Window
{
    internal EmitterInput? Selected {get;private set;}
    internal PanelPicker(FloorBuilding project,FloorRoom room,double? need,int quantity)
    {
        Title="LoopFORGE · Heizkörper für "+room.Name;
        Width=Math.Min(1020,SystemParameters.WorkArea.Width);Height=Math.Min(660,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new DockPanel{Margin=new(20)};
        Content=body;
        void Add(UIElement item,Dock dock=Dock.Top){DockPanel.SetDock(item,dock);body.Children.Add(item);}
        var info=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,8)};
        Add(new TextBlock{FontWeight=FontWeights.SemiBold,FontSize=18,Text=
            (need==null?"Restbedarf noch offen":$"Restbedarf {need:N0} W")+
            $"    ·    {project.FlowC:G}/{project.ReturnC:G} °C    ·    Raum {room.SetpointC:G} °C    ·    {quantity} Stück"});
        Add(new TextBlock{Text="Hersteller, Baureihe, Typ oder Maße in mm eingeben, z. B. Purmo Compact 22 1000 600",Margin=new(0,10,0,6)});
        var query=new TextBox{Padding=new(6)};
        Add(query);
        var only=new CheckBox{Content="Nur ausreichend starke Modelle mit gültiger Kennlinie · kleinste passende Leistung zuerst",
            IsEnabled=need is >0,Margin=new(0,10,0,8)};
        Add(only);
        Add(new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,0),Text=
            $"{PanelLibrary.ReviewedCount:N0} Modelle für die Vorplanung · logarithmische Umrechnung an belegten Temperaturpunkten. "+
            "Bei fehlender Leistung Filter aufheben. Abweichende Daten bleiben Entwürfe."});
        Add(info);
        var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};
        bottom.Children.Add(new Button{Content="Abbrechen",IsCancel=true,Padding=new(12,6,12,6)});
        var pick=new Button{Content="Auswählen",Margin=new(10,0,0,0),IsDefault=true,Padding=new(12,6,12,6)};
        bottom.Children.Add(pick);Add(bottom,Dock.Bottom);
        var detail=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,0)};
        Add(detail,Dock.Bottom);
        var list=new ListBox{DisplayMemberPath="Text",HorizontalContentAlignment=HorizontalAlignment.Stretch};
        body.Children.Add(list);
        void Refresh()
        {
            list.ItemsSource=null;pick.IsEnabled=false;detail.Text="";
            try
            {
                var values=RadiatorChoices.Options(project,room,query.Text,quantity,need,only.IsChecked==true).Take(201).ToArray();
                list.ItemsSource=values.Take(200).ToArray();
                if(values.Length>0)list.SelectedIndex=0;
                info.Text=(values.Length==0?"Keine passenden Treffer. Filter aufheben oder belegte Kennlinie ergänzen.":
                    values.Length>200?"Erste 200 Treffer · Suche verfeinern":values.Length+" Treffer");
            }
            catch(Exception e){info.Text=e.Message;}
        }
        list.SelectionChanged+=(_,_)=>{
            pick.IsEnabled=list.SelectedItem!=null;
            if(list.SelectedItem is RadiatorChoices.Choice c)
                detail.Text=$"{c.Input.Source} · Exponent {c.Input.Exponent:G} · "+(c.Watts==null?"Keine Leistungsanrechnung.":"Auslegungswert bei Projekttemperatur.");
        };
        pick.Click+=(_,_)=>{if(list.SelectedItem is RadiatorChoices.Choice c){Selected=c.Input;DialogResult=true;}};
        only.Click+=(_,_)=>Refresh();
        query.TextChanged+=(_,_)=>Refresh();
        only.IsChecked=need is >0 && PanelLibrary.ReviewedCount>0;
        Refresh();Loaded+=(_,_)=>query.Focus();
    }
}
