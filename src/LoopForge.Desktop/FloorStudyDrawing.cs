using Point = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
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
