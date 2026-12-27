using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        sealed class ThermalMap(FieldMesh mesh,double aspect):Control
        {
            public override void Render(DrawingContext c)
            {
                double w=Math.Min(Bounds.Width,Bounds.Height*aspect),h=w/aspect;
                double dx=w/mesh.Columns,dy=h/mesh.Rows;
                for(int i=0;i<mesh.SurfaceK.Length;i++)
                {
                    double t=mesh.PeakK==mesh.MinimumK?.5:(mesh.SurfaceK[i]-mesh.MinimumK)/(mesh.PeakK-mesh.MinimumK);
                    byte Mix(int a,int b)=>(byte)Math.Round(a+(b-a)*t);
                    var ink=new SolidColorBrush(Color.FromRgb(Mix(15,248),Mix(90,132),Mix(123,36)));
                    c.FillRectangle(ink,new Rect((Bounds.Width-w)/2+(i%mesh.Columns)*dx,
                        (Bounds.Height-h)/2+(i/mesh.Columns)*dy,dx+.2,dy+.2));
                }
            }
        }

        async Task SurfaceDialog(FloorRun run)
        {
            var snapshot=result??throw new InvalidDataException("Zuerst Kreise auslegen.");
            var files=await owner.StorageProvider.OpenFilePickerAsync(new(){
                Title="Wärmeleitfähigkeit, Schichtaufbau und Randbedingungen laden",
                FileTypeFilter=[new FilePickerFileType("Bodenaufbau"){Patterns=["*.surface.json","*.json"]}]});
            if(files.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
            var data=Engine.Parse<FieldAssembly>(Engine.Read(path));
            var trial=await Task.Run(()=>Engine.Field(snapshot,run,data));
            if(!ReferenceEquals(snapshot,result))throw new InvalidDataException("Auslegung geändert. Erneut prüfen.");
            var map=trial.Fine;
            string state=trial.Status switch {
                Status.NON_CONVERGED=>"Verfeinerung weicht zu stark ab. Keine Bewertung.",
                Status.INFEASIBLE=>"Oberflächengrenze überschritten.",
                _=>"Temperaturfeld zur Prüfung · keine Freigabe."};
            var view=Stack(10,T(state,16,Ink,true),Note(trial.Source),
                new ThermalMap(map,run.Panel.Width/run.Panel.Height){Height=265},
                GridOf("*,*",T($"Minimum  {map.MinimumK-273.15:N2} °C",14,Blue,true),
                    T($"Spitze  {map.PeakK-273.15:N2} °C",14,"#A64519",true)),
                Note($"Grenze {trial.LimitK-273.15:N1} °C · {(trial.SolvedFlow?"Betriebspunkt":"Auslegungswert")} {trial.FlowM3S*3600000:N1} l/h"),
                Note($"Zellen {map.Columns} × {map.Rows} × {map.Layers} · Änderung durch Verfeinerung {trial.PeakChangeK:N3} K / {trial.HeatChangeW:N2} W"),
                Note($"Rücklauf {map.ReturnK-273.15:N2} °C · oben {map.UsefulW:N1} W · unten {map.LowerW:N1} W · Bilanzfehler {map.ResidualW:G3} W"),
                Note("Separate Feldrechnung für eine homogene Platte mit gedämmten Rändern. Die Gebäudebilanz bleibt unverändert."));
            await Form("Oberflächentemperatur · "+run.Id,view,()=>Task.FromResult(true),"Schließen");
        }
    }
}
