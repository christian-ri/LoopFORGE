using Avalonia.Controls;
using LoopForge.Core;
using Point = LoopForge.Core.Point;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        static string Category(WallCategory c)=>c==WallCategory.Exterior?"Außenwand":"Innenwand";

        Control WallTypeSettings()
        {
            var plan=PlanData;
            var rows=Stack(8,T("Wandtypen",15,Ink,true));
            foreach(var type in plan.WallTypes)
            {
                if(type.SourceDepthM is double depth)rows.Children.Add(Note($"IFC-Wandbreite {depth*100:N1} cm · Schichten für die Wärmeberechnung separat prüfen."));
                rows.Children.Add(AssemblyRow($"{type.Id} · {Category(type.Category)}",type.Assembly,assembly=>
                    model with {Plan=plan with {WallTypes=plan.WallTypes.Select(t=>t.Id==type.Id?t with {Assembly=assembly}:t).ToArray()}}));
            }
            rows.Children.Add(Row(
                ButtonFor("Außenwandtyp hinzufügen",async()=>await Try(()=>AddType(WallCategory.Exterior))),
                ButtonFor("Innenwandtyp hinzufügen",async()=>await Try(()=>AddType(WallCategory.Interior)))));
            return rows;
        }

        async Task AddType(WallCategory category)
        {
            var plan=PlanData;
            var id=NewId(category==WallCategory.Exterior?"AW":"IW",plan.WallTypes.Select(t=>t.Id));
            var seed=plan.WallTypes.First(t=>t.Category==category).Assembly with {Name=Category(category)+" "+id.Split('-')[1]};
            await EditAssembly($"{Category(category)} · {id}",seed,assembly=>model with {
                Plan=plan with {WallTypes=[..plan.WallTypes,new(id,category,assembly)]}});
        }

        async Task EditWall(FloorRoom room,Point a,Point b,PlanWall? existing=null,bool partition=false)
        {
            if(BuildingGeometry.Distance(a,b)<.01)throw new InvalidDataException("Wand braucht zwei verschiedene Punkte.");
            var plan=PlanData;
            bool free=partition || existing?.Form==WallForm.Partition;
            bool shared=existing?.AdjacentId!=null;
            var options=plan.WallTypes.Where(t=>t.Category==(shared||free?WallCategory.Interior:WallCategory.Exterior)).ToArray();
            var types=new ComboBox{ItemsSource=options.Select(t=>$"{t.Assembly.Name} · {(t.SourceDepthM??t.Assembly.Layers.Sum(l=>l.ThicknessM))*100:N1} cm · {t.Id}").ToArray(),
                SelectedIndex=existing==null?0:Array.FindIndex(options,t=>t.Id==existing.TypeId)};
            string id=existing?.Id??NewId("W",plan.Walls.Select(w=>w.Id));
            var control=Stack(10,Note($"{room.Name} · {BuildingGeometry.Distance(a,b):N2} m"),
                T("Wandaufbau",13,Ink,true),types);
            var form=new ComboBox{ItemsSource=new[]{"Durchgehende Wand","Offene Raumgrenze","Niedrige Wand"},
                SelectedIndex=existing?.Form switch {WallForm.OpenBoundary=>1,WallForm.Low=>2,_=>0}};
            if(shared)control.Children.Add(Stack(4,T("Abgrenzung",13,Ink,true),form));
            var heightFields=Stack(5);
            double maximum=Math.Min(room.HeightM,model.Rooms.FirstOrDefault(r=>r.Id==existing?.AdjacentId)?.HeightM??room.HeightM);
            var height=NumberEntry(heightFields,"Wandhöhe · m",existing?.HeightM??(free?maximum:Math.Min(1.1,maximum)));
            heightFields.IsVisible=free || shared && form.SelectedIndex==2;
            form.SelectionChanged+=(_,_)=>heightFields.IsVisible=free || shared && form.SelectedIndex==2;
            control.Children.Add(heightFields);
            await Form(free?"Teilwand":"Wand bearbeiten",control,()=>{
                var picked=options[types.SelectedIndex];
                WallForm shape=free?WallForm.Partition:shared?(WallForm)form.SelectedIndex:WallForm.Full;
                var item=new PlanWall(id,picked.Id,room.Id,existing?.AdjacentId,a,b)
                {
                    FaceOffsetM=existing?.FaceOffsetM,Unheated=existing?.Unheated,Terrain=existing?.Terrain,FromContour=existing?.FromContour??false,Form=shape,
                    HeightM=heightFields.IsVisible?height():null
                };
                activeWall=id;
                Change(model with {Plan=plan with {Walls=[..plan.Walls.Where(w=>w.Id!=id),item]}});
                return Task.FromResult(true);
            });
        }

        static (double Offset,double Error) ProjectOnWall(PlanWall w,Point p)
        {
            double length=BuildingGeometry.Distance(w.Start,w.End);
            double distance=((p.X-w.Start.X)*(w.End.X-w.Start.X)+(p.Y-w.Start.Y)*(w.End.Y-w.Start.Y))/length;
            double offset=Math.Clamp(distance,0,length);
            return (offset,BuildingGeometry.Distance(p,BuildingGeometry.Along(w,offset)));
        }

        async Task CreateOpening(PlanWall wall,Point a,Point b,OpeningKind kind)
        {
            var plan=PlanData;
            double first=ProjectOnWall(wall,a).Offset,second=ProjectOnWall(wall,b).Offset;
            double width=Math.Abs(second-first);
            if(width<.05)throw new InvalidDataException("Öffnungsbreite muss mindestens 5 cm betragen.");
            double top=wall.HeightM??model.Rooms.Where(r=>r.Id==wall.RoomId||r.Id==wall.AdjacentId).Min(r=>r.HeightM);
            double sill=kind==OpeningKind.Window?Math.Min(.9,top*.4):0;
            double height=Math.Min(top-sill,kind==OpeningKind.Window?1.2:2.05);
            var opening=new WallOpening(NewId("O",plan.Openings.Select(o=>o.Id)),wall.Id,kind,
                Math.Min(first,second),width,height,model.OpeningUw){SillM=sill};
            await SaveOpening(opening);
        }

        static string OpeningLabel(OpeningKind kind)=>kind switch
        {OpeningKind.Door=>"Tür",OpeningKind.Passage=>"Durchgang",_=>"Fenster"};

        async Task SaveOpening(WallOpening input)
        {
            var plan=PlanData;
            var fields=Stack(9,Note($"{input.WallId} · {input.Id}"));
            var kind=new ComboBox {ItemsSource=Enum.GetValues<OpeningKind>().Select(OpeningLabel).ToArray(),SelectedIndex=(int)input.Kind};
            fields.Children.Add(kind);
            var position=NumberEntry(fields,"Abstand vom Wandanfang · m",input.OffsetM);
            var width=NumberEntry(fields,"Breite · m",input.WidthM);
            var height=Entry(fields,"Lichte Laibungshöhe · m",input.HeightM.ToString("G10"));
            var sill=Entry(fields,"Unterkante der Laibung über Fertigfußboden · m",input.SillM.ToString("G10"));
            var head=Note("");
            fields.Children.Add(head);
            double ReadHeight()=>ParseNumber(height.Text,"Laibungshöhe");
            double ReadSill()=>kind.SelectedIndex==(int)OpeningKind.Window?ParseNumber(sill.Text,"Unterkante"):0;
            void UpdateHead()
            {
                try { head.Text=$"Oberkante der Laibung · {ReadSill()+ReadHeight():N2} m über Fertigfußboden"; }
                catch(FormatException) {head.Text="Unterkante und Laibungshöhe vervollständigen.";}
            }
            height.TextChanged+=(_,_)=>UpdateHead();
            sill.TextChanged+=(_,_)=>UpdateHead();
            kind.SelectionChanged+=(_,_)=>UpdateHead();
            UpdateHead();
            var thermal=Stack(5);
            var u=NumberEntry(thermal,"U-Wert · W/(m²K)",input.U);
            thermal.IsVisible=input.Kind!=OpeningKind.Passage;
            kind.SelectionChanged+=(_,_)=>thermal.IsVisible=kind.SelectedIndex!=(int)OpeningKind.Passage;
            fields.Children.Add(thermal);
            await Form("Öffnung auf der Wand",fields,()=>{
                var choice=(OpeningKind)kind.SelectedIndex;
                Change(model with {Plan=plan with {Openings=[..plan.Openings.Where(o=>o.Id!=input.Id),
                    input with {Kind=choice,OffsetM=position(),WidthM=width(),HeightM=ReadHeight(),
                        SillM=ReadSill(),U=thermal.IsVisible?u():input.U}]}});
                activeWall=input.WallId;return Task.FromResult(true);
            });
        }

        async Task ManageOpenings(PlanWall wall)
        {
            var work=PlanData.Openings.Where(o=>o.WallId==wall.Id).ToArray();
            if(work.Length==0){SetNote("Fenster oder Tür direkt auf dieser Wand einzeichnen.");return;}
            var select=new ComboBox {ItemsSource=work.Select(o=>$"{o.Id} · {OpeningLabel(o.Kind)} · {o.WidthM:N2} m").ToArray(),SelectedIndex=0};
            var remove=new CheckBox{Content="Ausgewählte Öffnung entfernen"};
            bool chosen=await Form("Öffnung auswählen",Stack(9,select,remove),()=>Task.FromResult(true),"Weiter");
            if(!chosen)return;
            var item=work[select.SelectedIndex];
            if(remove.IsChecked==true){var p=PlanData;Change(model with {Plan=p with {Openings=p.Openings.Where(o=>o.Id!=item.Id).ToArray()}});}
            else await SaveOpening(item);
        }

        async Task DeleteWall(PlanWall wall)
        {
            var plan=PlanData;
            await Form("Wand entfernen",Note($"{wall.Id} und zugehörige Öffnungen entfernen."),()=>{
                Change(model with {Plan=plan with {Walls=plan.Walls.Where(w=>w.Id!=wall.Id).ToArray(),
                    Openings=plan.Openings.Where(o=>o.WallId!=wall.Id).ToArray()}});
                activeWall=null;return Task.FromResult(true);},"Entfernen");
        }
    }
}
