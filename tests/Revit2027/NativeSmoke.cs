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
                var input=LoopForge.Tests.EquipmentFixture.Mixed(test.ProjectInformation.UniqueId,storey.UniqueId);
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
                if(equipment.Values.Select(i=>i.Symbol.Kind).Distinct().Count()!=6)
                    throw new InvalidDataException("Missing generic equipment category.");
                foreach(var (id,unit) in equipment)
                {
                    var item=(FamilyInstance)read.elements[id];
                    foreach(var (name,metres) in unit.Symbol.DimensionsM)
                    {
                        var parameter=item.Symbol.LookupParameter("LF_G2_"+name);
                        if(parameter==null||Math.Abs(Metres(parameter.AsDouble())-metres)>1e-8)
                            throw new InvalidDataException("Type dimension mismatch · "+id+" · "+name);
                    }
                    foreach(var (name,value) in unit.Symbol.Options)
                        if(item.Symbol.LookupParameter("LF_G2_"+name)?.AsString()!=value)
                            throw new InvalidDataException("Type option mismatch · "+id+" · "+name);
                    var ports=item.MEPModel.ConnectorManager.Connectors.Cast<Connector>().ToArray();
                    if(ports.Length!=unit.Symbol.Ports.Length||ports.Any(c=>!c.IsConnected)||
                        item.LookupParameter("LF_ID").AsString()!=id)
                        throw new InvalidDataException("Disconnected generic equipment or missing identity · "+id);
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
