using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        readonly BuildingCamera buildingCamera=new();

        Control GeometryPane()
        {
            var modes=WrapPanelFor(ViewButton("Grundriss",0),ViewButton("3D",1),ViewButton("Außenansicht",2));
            Button ViewButton(string label,int mode)=>ButtonFor(label,()=>{
                if(mode!=geometryMode)CancelDrawing();
                geometryMode=mode;owner.studioGeometryMode=mode;owner.SaveStudioPreferences();Rebuild();
            },geometryMode==mode);
            var options=Row();
            Control canvas;
            string detail;
            if(geometryMode==0)
            {
                var plan=MakePlan();
                canvas=plan;
                var snapping=new CheckBox { Content="Fangen",IsChecked=snap,VerticalAlignment=VerticalAlignment.Center };
                snapping.IsCheckedChanged+=(_,_)=>{snap=snapping.IsChecked==true;Rebuild();};
                ToolTip.SetTip(snapping,"Eckpunkte, Kanten und Fluchten fangen. Öffnungen bleiben immer an ihrer Wand.");
                options.Children.Add(snapping);
                if(routed)
                {
                    var connections=new CheckBox { Content="Anbindungen",IsChecked=leads,VerticalAlignment=VerticalAlignment.Center };
                    connections.IsCheckedChanged+=(_,_)=>{leads=connections.IsChecked==true;Rebuild();};
                    options.Children.Add(connections);
                }
                options.Children.Add(ButtonFor("Einpassen",plan.Fit));
                detail=draw!=null?note:plan.Issues.Length>0?"Rot gestrichelt · Raumgrenzen prüfen. ! markiert die betroffene Kante.":routed?"Orange umrandet · vorgesehene Fläche ohne zulässigen Kreis":
                    "Wand oder Raum auswählen · Mausrad zoomt · Ziehen verschiebt den Plan";
            }
            else
            {
                canvas=new BuildingView(project,levelId,buildingCamera,geometryMode==2);
                options.Children.Add(ButtonFor("Einpassen",()=>{buildingCamera.Zoom=1;Rebuild();}));
                detail=project.Rooms.Length==0 && project.Layout?.Levels.All(l=>l.Draft?.Rooms.Length is null or 0)!=false
                    ?"Im Grundriss einen Raum zeichnen."
                    :"Wand- und Geschossmodell · Ziehen dreht die Ansicht · Mausrad zoomt";
            }
            var toolbar=GridOf("*,Auto",WrapPanelFor(modes,LevelSelector()),options);
            toolbar.Margin=new(12,9,12,4);
            var caption=T(detail,12,Blue);
            caption.Margin=new(12,7);
            var map=Box(Vertical("Auto,*,Auto",toolbar,canvas,caption),pad:0);
            map.Margin=new(0,0,12,0);
            return map;
        }
    }
}
