using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed class ProfileWindow : Window
{
    internal DistributionProfile? Profile {get;private set;}
    public ProfileWindow(DistributionProfile? old)
    {
        Title="LoopFORGE · Zweirohrnetz und Ventilprofile";
        Width=690;Height=740;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new StackPanel{Margin=new(18)};
        Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var de=CultureInfo.GetCultureInfo("de-DE");
        void Label(string text)=>panel.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new(0,6,0,2)});
        TextBox Entry(string title,string? text)
        {
            Label(title);
            var box=new TextBox{Text=text??"",Padding=new(4)};
            panel.Children.Add(box);return box;
        }
        double Parse(string text)=>double.Parse(text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture);
        Func<double> Number(string title,double? value,bool zero=false)
        {
            var field=Entry(title,value?.ToString("R",de));
            return ()=>{
                if(!double.TryParse(field.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double x)
                    ||!double.IsFinite(x)||x<0||(!zero && x==0))throw new InvalidDataException(title+" prüfen.");
                return x;
            };
        }
        Label("Gemeinsames Temperaturniveau · je Profil ein Ventil pro Verbraucher. Angaben aus geprüften Datenblättern übernehmen. Die Berechnung ermittelt Einstellvorschläge.");
        var reference=Entry("Quelle und Versionsstand aller Kennlinien",old?.Evidence);
        var head=Number("Pumpendruck bei Nullförderung (Pa)",old?.ShutoffPa);
        var curve=Number("Pumpenkennlinie · quadratischer Abfall (Pa·s²/m⁶)",old?.PumpCurvePaS2M6,true);
        var source=Number("Erzeugerwiderstand (Pa·s²/m⁶)",old?.SourceResistancePaS2M6);
        var max=Number("Erzeugerleistung (W)",old?.CapacityW);
        var tol=Number("Zulässige Volumenstromabweichung (%)",old?.Tolerance*100,true);
        var bore=Number("Innendurchmesser Zuleitung und Heizkörperanschlüsse (mm)",old?.FeedBoreM*1000);
        var rough=Number("Rauheit Zuleitung (mm)",old?.FeedRoughnessM*1000,true);
        var k=Number("Summe ζ je Zuleitung, ohne Verteiler",old?.FeedLocalK,true);
        var header=Number("Zusätzliches ζ je Verteilerbalken (0 bei Direktanschluss)",old?.HeaderLocalK,true);
        var port=Number("FBH-Anschlusswiderstand je Kreis (Pa·s²/m⁶), 0 ohne FBH",old?.FloorPortResistancePaS2M6,true);
        Label("Einstellwerte je Profil als Name=Kv in m³/h, getrennt durch Semikolon. Unbenutzte Profile leer lassen.");
        Func<Setting[]> Settings(string label,Setting[]? previous)
        {
            var field=Entry(label,string.Join("; ",(previous??[]).Select(v=>v.Name+"="+v.KvM3H.ToString("R",de))));
            return ()=>field.Text.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(pair=>{
                var fields=pair.Split('=',StringSplitOptions.TrimEntries);
                if(fields.Length!=2 || fields[0].Length==0 || !(Parse(fields[1])>0))throw new InvalidDataException(label+" prüfen.");
                return new Setting(fields[0],Parse(fields[1]));
            }).ToArray();
        }
        var hk=Settings("Heizkörperventil",old?.RadiatorSettings);
        var floor=Settings("FBH-Verteiler",old?.FloorSettings);
        var message=new TextBlock{Foreground=System.Windows.Media.Brushes.Firebrick,TextWrapping=TextWrapping.Wrap,Margin=new(0,8,0,8)};
        panel.Children.Add(message);
        var ok=new Button{Content="Anlagendaten übernehmen",Padding=new(8)};
        panel.Children.Add(ok);
        ok.Click+=(_,_)=>{
            try
            {
                if(string.IsNullOrWhiteSpace(reference.Text)||tol()>=100)throw new InvalidDataException("Quelle und Toleranz prüfen.");
                Profile=new(reference.Text,head(),curve(),source(),max(),tol()/100,bore()/1000,rough()/1000,k(),header(),port(),hk(),floor());
                DialogResult=true;
            }
            catch(Exception ex){message.Text=ex.Message;}
        };
    }
}
