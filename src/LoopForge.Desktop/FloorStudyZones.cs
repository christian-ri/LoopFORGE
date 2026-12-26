using Avalonia.Controls;
using LoopForge.Core;
using Point = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task ClearHeatingAreas()
        {
            if(Room is not {} room)return;
            bool confirmed=await Form("Verlegeflächen ersetzen",Note($"Verlegeflächen in „{room.Name}“ zurücksetzen."),
                ()=>Task.FromResult(true),"Zurücksetzen");
            if(!confirmed)return;
            var plan=PlanData;
            Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?r with {HeatingAreas=[]}:r).ToArray(),
                Plan=plan with {Zones=plan.Zones.Where(z=>z.Kind!=FloorZoneKind.Heating||z.RoomId!=room.Id).ToArray()}});
            StartDraw("panel");
        }

        static string ZoneName(FloorZoneKind kind)=>kind switch
        { FloorZoneKind.Corridor=>"Zuleitungszone",FloorZoneKind.Perimeter=>"Randzone",FloorZoneKind.Heating=>"Verlegefläche",_=>"Aussparung" };

        async Task CreateZone(string mode,Point[] contour)
        {
            if(RoomContour.Panels(contour).Length==0)
                throw new InvalidDataException("Für die Kreisplanung eine rechtwinklige Zone zeichnen. L- und U-Formen sind möglich.");
            var kind=mode switch
            {
                "panel"=>FloorZoneKind.Heating,"corridor"=>FloorZoneKind.Corridor,"perimeter"=>FloorZoneKind.Perimeter,_=>FloorZoneKind.Exclusion
            };
            var plan=PlanData;
            var zone=new FloorZone(NewId("Z",plan.Zones.Select(z=>z.Id)),kind,RoomContour.Bounds(contour),
                kind==FloorZoneKind.Corridor?null:roomId) {Contour=contour};
            void Save(double? pitch)
            {
                var draft=model with {Plan=plan with {Zones=[..plan.Zones,zone with {PitchM=pitch}]}};
                BuildingFloor.Preview(draft);
                CancelDrawing();
                Change(draft);
            }
            if(kind!=FloorZoneKind.Perimeter){Save(null);return;}
            var fields=Stack(8,Note($"{zone.AreaM2:N2} m²"));
            var pitchInput=NumberEntry(fields,"Maximaler Rohrabstand · cm",12);
            await Form(ZoneName(kind),fields,()=>{Save(pitchInput()/100);return Task.FromResult(true);});
        }

        async Task EditZones()
        {
            var plan=PlanData;
            var zones=plan.Zones;
            var pick=new ComboBox {ItemsSource=zones.Select(z=>$"{ZoneName(z.Kind)} · {z.Id} · {z.AreaM2:N2} m²").ToArray(),SelectedIndex=0};
            await Form("Zone entfernen",Stack(10,pick),()=>{
                Change(model with {Plan=plan with {Zones=zones.Where(z=>z.Id!=zones[pick.SelectedIndex].Id).ToArray()}});
                return Task.FromResult(true);
            },"Entfernen");
        }
    }
}
