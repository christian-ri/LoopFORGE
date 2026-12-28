using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using LoopForge.Core;
using LoopForge.Application;

namespace LoopForge.Revit2027;

internal sealed class RadiatorWindow:Window
{
    internal EmitterInput? Value {get;private set;}
    internal RadiatorWindow(FloorBuilding project,FloorRoom room,EmitterInput? old,double? need)
    {
        Title="LoopFORGE · Heizkörper · "+room.Name;
        Width=640;Height=Math.Min(700,SystemParameters.WorkArea.Height);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new StackPanel{Margin=new(20)};
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var standard=project.Equipment?.Radiator??new RadiatorSize();
        var entry=old??EmitterInput.From(null) with {
            WidthM=standard.WidthM,HeightM=standard.HeightM,DepthM=standard.DepthM,Ports=standard.Ports};
        void Note(string label)=>body.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,Margin=new(0,4,0,6)});
        Note(need is double goal?$"Noch zu decken ohne diese Position: {goal:N0} W · {project.FlowC:G}/{project.ReturnC:G} °C":
            "Für den Leistungsabgleich zuerst Standort und Hülle prüfen und die Auslegung aktualisieren.");
        var row=new WrapPanel();
        body.Children.Add(row);
        var count=new TextBox{Text=entry.Count.ToString(),Width=48,Padding=new(4)};
        var header=new CheckBox{Content="Über HK-Verteiler",IsChecked=entry.ViaHeader,Margin=new(16,6,16,0)};
        var choose=new Button{Content="Heizkörper wählen …",Padding=new(10,5,10,5)};
        row.Children.Add(new TextBlock{Text="Anzahl   ",Margin=new(0,6,0,0)});
        row.Children.Add(count);row.Children.Add(header);row.Children.Add(choose);
        TextBox Entry(string title)
        {
            var line=new DockPanel{Margin=new(0,5,0,0)};body.Children.Add(line);
            line.Children.Add(new TextBlock{Text=title,Width=225,VerticalAlignment=VerticalAlignment.Center});
            var field=new TextBox{Padding=new(4)};line.Children.Add(field);return field;
        }
        var model=Entry("Modell");var source=Entry("Quelle und Bereichsnachweis");
        var width=Entry("Breite (mm)");var height=Entry("Höhe (mm)");var depth=Entry("Tiefe (mm)");
        var form=new SizeForm("Anschlüsse");
        var ports=form.Connection(entry.Ports??new());
        var mount=new StackPanel();
        EquipmentWindow.Bind(mount,form);
        mount.Children.Add(new TextBlock{Text=EquipmentEditor.PortHelp,TextWrapping=TextWrapping.Wrap});
        body.Children.Add(new Expander{Header="Anschlusslage und Montage",Content=mount});
        var watts=Entry("Bezugsleistung je Stück (W)");var excess=Entry("Bezugsübertemperatur (K)");
        var exponent=Entry("Exponent");var min=Entry("Min. Übertemperatur (K)");var max=Entry("Max. Übertemperatur (K)");
        var loss=Entry("Widerstand (Pa·s²/m⁶)");
        Note("Katalog mit Herstellerraster · Min. und Max. leer lassen. Manuelle Kennlinien verwenden das arithmetische Mittel. Für die Hydraulik ist der Widerstand nötig.");
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=System.Windows.Media.Brushes.Firebrick};
        body.Children.Add(status);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        body.Children.Add(buttons);
        buttons.Children.Add(new Button{IsCancel=true,Content="Abbrechen",Padding=new(10,5,10,5)});
        var save=new Button{Content="Übernehmen",Margin=new(8,0,0,0),Padding=new(10,5,10,5)};
        buttons.Children.Add(save);
        void Fill()
        {
            string Text(double? value)=>value?.ToString("R")??"";
            model.Text=entry.Product;source.Text=entry.Source;
            width.Text=Text(entry.WidthM*1000);height.Text=Text(entry.HeightM*1000);depth.Text=Text(entry.DepthM*1000);
            watts.Text=Text(entry.Watts);excess.Text=Text(entry.Excess);exponent.Text=Text(entry.Exponent);
            min.Text=Text(entry.Minimum);max.Text=Text(entry.Maximum);loss.Text=Text(entry.Resistance);
        }
        int Count()=>int.Parse(count.Text);
        void Choose()
        {
            try
            {
                var dlg=new PanelPicker(project,room,need,Count()){Owner=this};
                if(dlg.ShowDialog()==true && dlg.Selected is {} choice){entry=choice;Fill();status.Text="";}
            }
            catch(Exception e){status.Text=e.Message;}
        }
        choose.Click+=(_,_)=>Choose();
        save.Click+=(_,_)=>{
            try
            {
                double? Read(TextBox field)=>string.IsNullOrWhiteSpace(field.Text)?null:
                    double.Parse(field.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
                var value=new EmitterInput(model.Text,source.Text,Read(watts),Read(excess),Read(exponent),Read(min),Read(max),
                    Read(loss),Count(),header.IsChecked==true,Read(width)/1000,Read(height)/1000,Read(depth)/1000,entry.Catalog){Ports=ports()};
                if(value is {WidthM:double w,HeightM:double h,DepthM:double d})
                    value.Ports.Locate("HK",w,d,h,project.Distribution?.FeedBoreM??.015);
                value.Resolve(0);
                Value=value;DialogResult=true;
            }
            catch(Exception e){status.Text=e.Message;}
        };
        Fill();
        if(old==null)ContentRendered+=(_,_)=>Choose();
    }
}
