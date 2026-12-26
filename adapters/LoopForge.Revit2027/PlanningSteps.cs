using System.Windows;
using System.Windows.Controls;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal sealed partial class HeatingWindow
{
    readonly StackPanel guide=new(){Visibility=Visibility.Collapsed,Margin=new(0,0,0,8)};

    void SelectStep(PlanningStage stage)
    {
        guide.Children.Clear();
        guide.Visibility=Visibility.Visible;
        var steps=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=5};
        foreach(var target in Enum.GetValues<PlanningStage>())
        {
            var step=new Button{Content=$"{(int)target+1}   {PlanningGuide.Label(target)}",Padding=new(8),
                FontWeight=stage==target?FontWeights.Bold:FontWeights.Normal,IsEnabled=stage!=target};
            step.Click+=async(_,_)=>await Run(()=>{SelectStep(target);return Task.CompletedTask;});
            steps.Children.Add(step);
        }
        guide.Children.Add(steps);
        var tools=new WrapPanel{Margin=new(0,6,0,0)};
        void Tool(string label,Func<Task> run)
        {
            var action=new Button{Content=label,Padding=new(8,5,8,5),Margin=new(0,0,6,0)};
            action.Click+=async(_,_)=>await Run(run);
            tools.Children.Add(action);
        }
        switch(stage)
        {
            case PlanningStage.Building:
                Tool("Standort und Hülle prüfen",()=>{ReviewSite();return Task.CompletedTask;});
                Tool("Bauteildaten übernehmen",Import);
                break;
            case PlanningStage.Rooms:
                Tool("Raumtemperaturen und Lasten prüfen",Edit);
                Tool("Grundriss in Desktop öffnen",Desktop);
                break;
            case PlanningStage.Emitters:
                Tool("Heizflächen je Raum",Edit);
                Tool("Zonen einlesen",ImportZones);
                Tool("Anlagendaten",Distribution);
                break;
            case PlanningStage.Results:
                Tool("Aktualisieren",AutoUpdate);
                Tool("Vorlauf vergleichen",CompareTemperature);
                break;
            case PlanningStage.Documents:
                Tool("Projektkopie speichern",Save);
                Tool("Belege in Desktop prüfen",Desktop);
                Tool("Entwurf exportieren",Export);
                break;
        }
        if(stage!=PlanningStage.Documents)
            Tool("Weiter · "+PlanningGuide.Label(stage+1),()=>{SelectStep(stage+1);return Task.CompletedTask;});
        Tool("Fachansicht",()=>{guide.Visibility=Visibility.Collapsed;return Task.CompletedTask;});
        guide.Children.Add(tools);
    }

    // Only immutable project data crosses the worker boundary. No Autodesk calls in the solver.
    async Task AutoUpdate()
    {
        var input=project;
        export.IsEnabled=false;result=null;loadReport=null;
        CheckFile();
        if(!ready){ShowProject();return;}
        CheckZones();
        notice.Text="Heizlast und Auslegung werden aktualisiert …";
        var state=await Task.Run(()=>PlanningGuide.Evaluate(input,BuildingLayout.GroundId));
        CheckFile();
        if(!state.Matches(project,BuildingLayout.GroundId))return;
        if(state.Active is {} active)
        {
            result=active;loadReport=state.Design==null?state.Loads:null;
            Display(active,state.Design!=null);
        }
        else ShowProject();
        if(state.Reason!=null)
        {
            notice.Foreground=System.Windows.Media.Brushes.SaddleBrown;
            notice.Text=PlanningGuide.Label(state.Attention)+" · "+state.Reason;
        }
        else notice.ClearValue(TextBlock.ForegroundProperty);
    }
}
