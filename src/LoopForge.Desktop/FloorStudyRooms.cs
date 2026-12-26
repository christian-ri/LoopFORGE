using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task EditRoom()
        {
            if(Room is not {} r)return;
            var fields=Stack(10);
            var name=Entry(fields,"Raumname",r.Name);
            var preset=RoomDefaults.Presets.SingleOrDefault(x=>x.Id==r.RoomTypeId);
            var choices=RoomDefaults.Presets.ToList();
            var suggested=preset??RoomDefaults.Suggest(r.Name);
            var types=new ComboBox{ItemsSource=choices.Select(x=>x.Display).ToArray(),
                SelectedIndex=suggested==null?-1:choices.IndexOf(suggested),
                PlaceholderText="Raumtyp auswählen",HorizontalAlignment=HorizontalAlignment.Stretch};
            var origin=Note(RoomDefaults.Origin(r));
            fields.Children.Add(origin);
            fields.Children.Add(types);
            var presetActions=Stack(6);
            fields.Children.Add(presetActions);
            fields.Children.Add(Note("Vorlage aus dem Bungalow · keine Normwerte. Ersetzt Solltemperatur, einfachen Luftwechsel und Bodengrenze. Getrennte Luftströme bleiben erhalten."));
            var temp=Entry(fields,"Solltemperatur · °C",r.SetpointC.ToString("R"));
            var inherited=new CheckBox { Content="Raumhöhe aus dem Geschoss übernehmen", IsChecked=r.InheritStoreyHeight };
            fields.Children.Add(inherited);
            var customHeight=Stack(6);
            var height=NumberEntry(customHeight,"Eigene lichte Höhe · m",r.HeightM);
            customHeight.IsVisible=!r.InheritStoreyHeight;
            inherited.IsCheckedChanged+=(_,_)=>customHeight.IsVisible=inherited.IsChecked!=true;
            fields.Children.Add(customHeight);
            var simple=Stack(6);
            fields.Children.Add(simple);
            var ach=Entry(simple,"Effektiver Luftwechsel · 1/h",r.AirChangesPerHour.ToString("R"));
            var extra=r.LoadInputs;
            var detailed=new CheckBox { Content="Getrennte Luftströme statt Luftwechsel", IsChecked=extra?.Air!=null };
            var streams=Stack(6);
            var direct=NumberEntry(streams,"Außenluft ohne Rückgewinnung inkl. Infiltration · m³/h",extra?.Air?.UnrecoveredM3H??0);
            var balanced=NumberEntry(streams,"Separate balancierte Lüftung · m³/h",extra?.Air?.BalancedM3H??0);
            var recovery=NumberEntry(streams,"Wärmerückgewinnung · %",extra?.Air?.RecoveryPercent??0);
            void UpdateAirMode()
            {
                streams.IsVisible=detailed.IsChecked==true;
                simple.IsVisible=!streams.IsVisible;
            }
            UpdateAirMode();
            detailed.IsCheckedChanged+=(_,_)=>UpdateAirMode();
            fields.Children.Add(detailed);
            fields.Children.Add(streams);
            fields.Children.Add(Note("Leer = offen und nicht berücksichtigt. Auch für eine bewusste Null die Quelle oder Begründung angeben.","#945017"));
            var bridge=Entry(fields,"Wärmebrücken gegen Außenluft · W/K",extra?.BridgeWK?.ToString("R"));
            var pickup=Entry(fields,"Zusätzliche Aufheizleistung · W",extra?.PickupW?.ToString("R"));
            bridge.Watermark=pickup.Watermark="Offen";
            var reference=Entry(fields,"Quelle oder Annahme der Zusatzwerte",extra?.Reference);
            RoomLoadInputs? ReadInputs()
            {
                RoomAirFlows? air=detailed.IsChecked==true?new(direct(),balanced(),recovery()):null;
                double? Optional(TextBox field,string label)=>string.IsNullOrWhiteSpace(field.Text)?null:ParseNumber(field.Text,label);
                var values=new RoomLoadInputs(Optional(bridge,"Wärmebrücken"),Optional(pickup,"Aufheizleistung"),reference.Text?.Trim()??"",air);
                if (values is { BridgeWK:null, PickupW:null, Air:null }) return null;
                values.Validate(r.Name);
                return values;
            }
            Func<UnheatedBoundary?> Buffer(string label,UnheatedBoundary? current)
            {
                var value=Entry(fields,label+" · °C (optional)",current?.TemperatureC.ToString("G10"));
                var origin=Entry(fields,"Quelle oder Annahme · "+label,current?.Reference);
                return ()=>string.IsNullOrWhiteSpace(value.Text)&&string.IsNullOrWhiteSpace(origin.Text)
                    ? null:new UnheatedBoundary(ParseNumber(value.Text??"",label),origin.Text?.Trim()??"");
            }
            fields.Children.Add(Note("Unbeheizte Nachbarräume nur für freie Restflächen eintragen. Aufbau von Boden und Dach prüfen. Beide Felder leer lassen für normale Randbedingungen."));
            var above=Buffer("Unbeheizt über der Decke",r.Above);
            var below=Buffer("Unbeheizt unter dem Boden",r.Below);
            var mat=Entry(fields,"Bodenbelag",r.Finish);
            var resist=NumberEntry(fields,"Widerstand Belag · m²K/W",r.FinishM2KW);
            var limit=Entry(fields,"Grenze mittlere Bodenoberfläche · °C",r.SurfaceLimitC.ToString("R"));
            var applyPreset=ButtonFor("Beispielwerte übernehmen",()=>{
                if(types.SelectedIndex<0)return;
                preset=choices[types.SelectedIndex];
                var values=preset.Apply(r,streams.IsVisible);
                temp.Text=values.SetpointC.ToString("R");
                if(!streams.IsVisible)ach.Text=values.AirChangesPerHour.ToString("R");
                limit.Text=values.SurfaceLimitC.ToString("R");
                origin.Text="Beispielannahme übernommen · "+preset.Label;
            });
            presetActions.Children.Add(applyPreset);
            applyPreset.IsEnabled=types.SelectedIndex>=0;
            types.SelectionChanged+=(_,_)=>applyPreset.IsEnabled=types.SelectedIndex>=0;
            var imported=Entry(fields,"Extern ermittelte Auslegungsheizlast · W (optional)",r.ExternalLoad?.Watts.ToString("G10"));
            var source=Entry(fields,"Quelle der externen Heizlast",r.ExternalLoad?.Reference);
            int wallCount=PlanData.Walls.Count(w=>w.RoomId==r.Id||w.AdjacentId==r.Id);
            fields.Children.Add(Note($"{wallCount} Wandsegmente · Öffnungen im Grundriss bearbeiten"));
            await Form("Raumwerte",fields,()=>{
                ReplaceRoom(r with{Name=name.Text??"",RoomTypeId=preset?.Id??r.RoomTypeId,SetpointC=ParseNumber(temp.Text,"Solltemperatur"),HeightM=inherited.IsChecked==true?ActiveLevel.HeightM:height(),InheritStoreyHeight=inherited.IsChecked==true,AirChangesPerHour=streams.IsVisible?r.AirChangesPerHour:ParseNumber(ach.Text,"Luftwechsel"),LoadInputs=ReadInputs(),Above=above(),Below=below(),
                    Finish=mat.Text??"",FinishM2KW=resist(),SurfaceLimitC=ParseNumber(limit.Text,"Oberflächentemperatur"),
                    ExternalLoad=string.IsNullOrWhiteSpace(imported.Text)?null:
                        new(ParseNumber(imported.Text,"Externe Heizlast"),source.Text?.Trim()??"")});
                return Task.FromResult(true);
            });
        }
        void ReplaceRoom(FloorRoom room)=>Change(model with {Rooms=model.Rooms.Select(r=>r.Id==room.Id?room:r).ToArray()});

        async Task RemoveRoom()
        {
            if(Room is not {} r)return;
            await Form("Raum entfernen",Note($"{r.Name} aus dieser Studie entfernen. Die Kreise werden bei der nächsten Berechnung neu erzeugt."),
                ()=>{
                    var plan=PlanData;
                    var walls=plan.Walls.Where(w=>w.RoomId!=r.Id && w.AdjacentId!=r.Id ||
                        w.FromContour && w.AdjacentId!=null).ToArray();
                    var next=model with {Rooms=model.Rooms.Where(x=>x.Id!=r.Id).ToArray(),
                        Partitions=model.Partitions.Where(p=>p.A!=r.Id&&p.B!=r.Id).ToArray(),
                        Plan=plan with {Walls=walls,Openings=plan.Openings.Where(o=>walls.Any(w=>w.Id==o.WallId)).ToArray(),
                            Zones=plan.Zones.Where(z=>z.RoomId!=r.Id).ToArray()}};
                    if(r.Contour!=null)next=next with {Plan=RoomWalls.Rebuild(next)};
                    Change(next);
                    return Task.FromResult(true);},"Entfernen");
        }
    }
}
