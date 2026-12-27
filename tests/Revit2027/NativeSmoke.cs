using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using LoopForge.Core;
using System.IO;
using static LoopForge.Revit2027.EquipmentFamily;

namespace LoopForge.Revit2027;

// Only compiled by an explicit lab build. Never opens, saves or edits a user document.
internal sealed partial class ModelSystem
{
    internal static void NativeSmoke(object? sender,IdlingEventArgs args)
    {
        if(sender is not UIApplication ui)return;
        ui.Idling-=NativeSmoke;
        string folder=Path.GetDirectoryName(typeof(ModelSystem).Assembly.Location)!;
        string report=Path.Combine(folder,"native-smoke.txt");
        void Log(string value)=>File.AppendAllText(report,value+Environment.NewLine);
        try
        {
            var app=ui.Application;
            Log("Revit "+app.VersionBuild);
            var installation=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Autodesk","RVT 2027");
            var template=Path.Combine(installation,"Family Templates","English","Metric Mechanical Equipment.rft");
            var test=app.NewProjectDocument(Path.Combine(installation,"Templates","English","Systems-Default_Metric.rte"));
            try
            {
                var storey=new FilteredElementCollector(test).OfClass(typeof(Level)).Cast<Level>().First();
                var box=new PlanBox(0,0,4,3);
                var room=new FloorRoom("R","Synthetic",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {
                    Heating=new(.5,new("Demo","Synthetic",3000,50,1,1,60,1e12)){Layout=new(1,true,1,.6,.1)},
                    ExternalLoad=new(1200,"Synthetic")
                };
                var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],Site=new("Synthetic","","Deutschland","Synthetic",true),
                    SourceDocument=test.ProjectInformation.UniqueId,EnvelopeSource=new(storey.UniqueId,[],[],[]),
                    Manifold=new(-1,1),Distribution=new("Synthetic",16000,1e10,1e10,5000,.1,.02,0,0,0,1e10,[new("A",1)],[new("B",1)])};
                var model=new ModelSystem(test,input);
                model.Resolve(true);
                Log(model.Summary);
                var pts=new Queue<XYZ>([new(-10,0,storey.ProjectElevation),new(-4,3,storey.ProjectElevation),new(6,-1,storey.ProjectElevation)]);
                var equipment=model.Configure(_=>pts.Dequeue());
                var pipe=new FilteredElementCollector(test).OfClass(typeof(FlexPipeType)).Cast<FlexPipeType>().First();
                var types=new FilteredElementCollector(test).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().ToArray();
                var supply=types.First(t=>t.SystemClassification==MEPSystemClassification.SupplyHydronic);
                var ret=types.First(t=>t.SystemClassification==MEPSystemClassification.ReturnHydronic);
                model.Create(equipment,pipe,supply,ret,template,()=>Log("Placement checkpoint"));
                var read=new ModelSystem(test,input);
                read.Resolve(false);
                foreach(var key in model.branches.Select(b=>b.Id+"-valve").Prepend("pump").Prepend("plant"))
                {
                    var item=(FamilyInstance)read.elements[key];
                    var ports=item.MEPModel.ConnectorManager.Connectors.Cast<Connector>().ToArray();
                    if(ports.Length!=equipment[key].Symbol.Ports.Length||ports.Any(c=>!c.IsConnected)||
                        item.LookupParameter("LF_ID").AsString()!=key)
                        throw new InvalidDataException("Disconnected generic equipment or missing identity · "+key);
                }
                var network=TwoPipe.Compile(read.design,read.Lengths());
                var result=TwoPipe.Solve(network);
                Log($"Hydraulic status {result.Balance.Status}");
                var key=model.branches.First().Id;
                read.Apply("Synthetic write",()=>Set(read.elements[key],"Status","Synthetic"));
                var updated=new ModelSystem(test,input);
                updated.Resolve(false);
                if(updated.elements[key].LookupParameter("LF_Status").AsString()!="Synthetic")throw new InvalidDataException("Parameter replay failed.");
                Log("PASS generated connectors, lengths, solve, parameter round-trip");
            }
            finally {test.Close(false);}
        }
        catch(Exception ex){Log("FAIL "+ex);}
    }
}
