using Avalonia.Controls;
using Avalonia.Layout;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        async Task Calculate(bool circuits)
        {
            StopGuide();
            await RunCalculation(()=>CalculateCurrent(circuits));
        }

        bool monitoring,fileConflict;

        // UX-07. Never publish or invalidate a later edit based on an older disk check.
        async Task MonitorRevision()
        {
            if(monitoring || busy || released || (result==null && heatLoads==null) ||
                (savedHash==null && project.EnvelopeSource?.Frame==null))return;
            var snapshot=project;
            var path=location;
            var hash=savedHash;
            monitoring=true;
            try
            {
                await Task.Run(()=>{
                    ProjectFiles.CheckRevision(path,hash);
                    ModelNotices.Local.Check(snapshot);
                });
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                if(!released && ReferenceEquals(project,snapshot) && location==path && savedHash==hash)
                    InvalidateRevision(e);
            }
            finally{monitoring=false;}
        }

        void CheckModelRevision()
        {
            try {ProjectFiles.CheckRevision(location,savedHash);ModelNotices.Local.Check(project);}
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                InvalidateRevision(e);
            }
        }

        void InvalidateRevision(Exception e)
        {
            fileConflict=e is IOException or UnauthorizedAccessException;
            StopGuide();
            scheduledInput=project;scheduledLevel=levelId;
            heatLoads=null;result=null;storeyDesigns.Clear();stale=true;routed=false;
            note=guideProblem=calculationError=Describe(e);
            attention=PlanningStage.Building;
            Rebuild();
        }

        async Task RunCalculation(Func<Task> calculate)
        {
            var revision=project;
            string selectedLevel=levelId;
            try
            {
                calculationError=null;
                ProjectFiles.CheckRevision(location,savedHash);
                await calculate();
                CheckModelRevision();
                if(ReferenceEquals(project,revision) && selectedLevel==levelId && CanExport)stale=false;
            }
            catch(Exception e)
            {
                if(!ReferenceEquals(project,revision) || selectedLevel!=levelId)return;
                storeyDesigns.Remove(levelId);
                result=null;
                routed=false;
                calculationError=Describe(e);
                issues=EnvelopeReview.Inspect(model);
                if(issues.Length>0 && heatLoads==null)
                {
                    showIssues=true;
                    roomId=issues[0].RoomId;
                    geometryMode=0;
                    view=PlanView;
                }
                note=calculationError;
                Rebuild();
                throw;
            }
        }

        async Task CalculateCurrent(bool circuits)
        {
            if(project.Site==null)
            {
                view=InputView;Rebuild();SetNote("Auslegungs-Außentemperatur unter Standort und Klima erfassen.",true);return;
            }
            if(project.EnvelopeSource!=null && !project.ReviewedModelAssumptions && project.Rooms.Any(r=>r.ExternalLoad==null))
            {
                view=InputView;Rebuild();
                SetNote("Vor der Berechnung die Revit-Hülle unter Standort & Klima prüfen und bestätigen.",true);return;
            }
            if(model.Rooms.Length==0 && (project.Layout?.Levels.Length??1)==1)
            {
                view=PlanView;Rebuild();SetNote("Zuerst mindestens einen Raum einzeichnen.",true);return;
            }
            string level=levelId;
            var snapshot=project;
            SetNote(circuits?"Heizkreise für "+ActiveLevel.Name+" werden ausgelegt …":"Gebäudeheizlast wird berechnet …");
            var loads=heatLoads??await Task.Run(()=>BuildingCalculation.Calculate(snapshot));
            if(!ReferenceEquals(snapshot,project) || level!=levelId)return;
            issues=EnvelopeReview.Inspect(model);
            heatLoads=loads;
            if(circuits)
            {
                var design=await Task.Run(()=>BuildingCalculation.Design(loads,level));
                if(!ReferenceEquals(snapshot,project)||level!=levelId)return;
                storeyDesigns[level]=design;
                result=design;routed=true;
                int count=design.Rooms.Sum(r=>r.Runs.Length);
                note=$"{count} Fußbodenkreise · {ActiveLevel.Name} · "+(design.DistributionStudy is {} study?
                    BuildingCalculation.DistributionLabel(study):"Hydraulik offen · "+design.DistributionIssue);
            }
            else
            {
                routed=storeyDesigns.TryGetValue(level,out var preserved);
                result=preserved??loads.Storeys.Single(l=>l.Id==level).Study;
                note="Heizlastabschätzung aktuell. Unter Heizflächen folgt die Auslegung für das gewählte Geschoss.";
            }
            if(result?.Rooms.Any(r=>r.EnvelopeWarning!=null)==true)
                note="Hülle unvollständig · Annahmen oder externe Lasten in den Raumdetails prüfen. "+note;
            Rebuild();
        }

        Task CompareCircuits()=>RunCalculation(CompareCurrent);

        async Task CompareCurrent()
        {
            var input=project;
            string level=levelId;
            if(input.Site==null){SetNote("Standort und Klima zuerst eingeben.",true);return;}
            SetNote("Verlegevarianten werden berechnet …");
            var loads=heatLoads??await Task.Run(()=>BuildingCalculation.Calculate(input));
            var variants=await Task.Run(()=>BuildingCircuitVariants.Compare(loads,level));
            if(!ReferenceEquals(input,project)||level!=levelId)return;
            string Label(CircuitObjective objective)=>objective switch
            {
                CircuitObjective.LowPressure=>"Geringer Rohrdruckverlust",
                CircuitObjective.MaximumOutput=>"Hohe Wärmeabgabe",
                _=>"Kurze Rohrwege"
            };
            var labels=variants.Select(v=>$"{Label(v.Objective)} · {v.TotalPipeM:N0} m · " +
                $"{v.PeakPipeDropPa/1000:N1} kPa · {v.UnmetW:N0} W offen · {v.UnroutedM2:N1} m² unverlegt").ToArray();
            var choice=new ComboBox {ItemsSource=labels,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            await Form("Verlegevarianten",Stack(9,Note("Die Varianten verwenden dieselben Verlege-, Rand-, Zuleitungs- und Aussparungszonen. Die Werte stammen aus dem gleichen Rechenmodell."),
                choice,Stack(5,labels.Select(label=>Note(label)).ToArray())),()=>{
                var picked=variants[choice.SelectedIndex];
                Change(model with {CircuitObjective=picked.Objective});
                heatLoads=loads with {Input=project};
                issues=EnvelopeReview.Inspect(model);
                storeyDesigns[level]=picked.Study;
                result=picked.Study;routed=true;
                note=Label(picked.Objective)+" · Variante übernommen";
                Rebuild();
                return Task.FromResult(true);
            });
        }
    }
}
