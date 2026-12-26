using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void NetworkEditorChecks(Action<string,Action> Test,
        Network two, Network one, WorkPlan plan, FloorInput panel, DesignInput catalog)
    {
        Test("EDIT-01 Start empty, persist open connections and finish the loop", () =>
        {
            var start=Drafts.Empty("  My project  ");
            Check(start.Network.Name=="My project" && start.Network.Links.Length==0);
            Project Replay(Project p) => Drafts.Prepare(EntryPoint.Parse<Project>(
                JsonSerializer.SerializeToUtf8Bytes(p,EntryPoint.Json)));
            var partial=Drafts.Connect(Replay(start),PartKind.Pump,new(new(0,0)),new(new(200,0)));
            var ends=Drafts.OpenEnds(partial.Network);
            Check(ends.Length==2 && start.Layout!.Nodes.Count==0);
            Reject("graph.cycles",()=>EntryPoint.Calculate(partial));
            var complete=Drafts.Connect(Replay(partial),PartKind.Emitter,new(default,ends[1]),new(default,ends[0]));
            Check(Drafts.OpenEnds(complete.Network).Length==0);
            Check(EntryPoint.Calculate(complete).Hydraulic.Result.Links.Length==2);
            Check(complete.Network.Links.Select(l=>complete.Layout!.Center(l)).Distinct().Count()==2);
            var removed=Drafts.Remove(complete,complete.Network.Links.Last().Id);
            var empty=Drafts.Remove(removed,removed.Network.Links.Single().Id);
            Check(Replay(empty).Network.ReferenceNode=="" && empty.Layout!.Nodes.Count==0);
        });

        Test("EDIT-02 Split, insert and reconnect without mutating an existing revision", () =>
        {
            var initial=Drafts.Circuit("Heizkreis");
            Check(EntryPoint.Calculate(initial).Heat.Links.Length==6);
            var tube=initial.Network.Links.OfType<Pipe>().First();
            var branch=Drafts.Split(initial,tube.Id);
            var inserted=Drafts.Split(initial,tube.Id,PartKind.Valve);
            Check(branch.Network.Nodes.Length==7 && inserted.Network.Nodes.Length==8 && initial.Network.Nodes.Length==6);
            Check(inserted.Network.Links.OfType<Valve>().Count()==2);
            foreach(var next in new[]{branch,inserted})
            {
                Near(next.Network.Links.OfType<Pipe>().Sum(p=>p.LengthM),initial.Network.Links.OfType<Pipe>().Sum(p=>p.LengthM),1e-12);
                Near(next.Network.Links.OfType<Pipe>().Sum(p=>p.LocalK),initial.Network.Links.OfType<Pipe>().Sum(p=>p.LocalK),1e-12);
                Check(EntryPoint.Calculate(next).Hydraulic.Result.CycleCount==1);
            }
            var reverse=Drafts.Replace(initial,tube with {From=tube.To,To=tube.From});
            Check(EntryPoint.Calculate(reverse).Hydraulic.Result.Links.Single(l=>l.Id==tube.Id).FlowM3S<0);
            var tee=branch.Network.Nodes.Last().Id;
            var closed=Drafts.Connect(branch,PartKind.Pipe,new(default,tee),new(default,tube.To));
            Check(EntryPoint.Calculate(closed).Hydraulic.Result.CycleCount==2);
            var loose=Drafts.Detach(initial,tube.Id,tube.From);
            Check(Drafts.OpenEnds(loose.Network).Length==2);
            var joined=Drafts.Join(loose,loose.Network.Nodes[^1].Id,tube.From);
            Check(Drafts.OpenEnds(joined.Network).Length==0);
            Check(EntryPoint.Calculate(joined).DesignSha256==EntryPoint.Calculate(initial).DesignSha256);
            var mapped=Drafts.Prepare(new(two,true,catalog,panel,plan));
            var after=Drafts.Remove(mapped,"E-11");
            Check(after.Catalog==null && after.Plan==null && after.Panel==panel && mapped.Plan==plan);
        });

        Test("VIS-04 Supply, return and bypass follow actual signed flow", () =>
        {
            var flow=NetworkSolver.Solve(two);
            var map=Schematic.Branches(two,flow);
            Check(map["S-01"]==Branch.Supply && map["V-11"]==Branch.Supply && map["R-11"]==Branch.Return);
            Check(map["E-11"]==Branch.Boundary && map["H-01"]==Branch.Boundary);
            var reversed=two with {Links=two.Links.Select(l=>l.Id=="R-11"?l with {From=l.To,To=l.From}:l).ToArray()};
            Check(Schematic.Branches(reversed,NetworkSolver.Solve(reversed))["R-11"]==Branch.Return);
            var bypass=two with {Links=[..two.Links,new Pipe("bypass","S","R",20,.012,0,1)]};
            Check(Schematic.Branches(bypass,NetworkSolver.Solve(bypass))["bypass"]==Branch.Mixed);
            var idle=flow with { Links=flow.Links.Select(l=>l.Id=="S-11"?l with {FlowM3S=0}:l).ToArray() };
            Check(Schematic.Branches(two,idle)["S-11"]==Branch.Unknown);
        });

        Test("VIS-03 Schematic edits retain calculation identity and preserve all components", () =>
        {
            foreach(var network in new[]{one,two})
            {
                var p=Drafts.Prepare(new(network,false));
                Check(p.Layout!.Nodes.Count==network.Nodes.Length);
                Check(network.Links.Select(l=>p.Layout.Center(l)).Distinct().Count()==network.Links.Length);
                var layout=p.Layout.Move(network.Nodes[0].Id,new(900,600)).Move(network.Links[0].Id,new(700,300));
                var moved=p with {Layout=layout};
                var saved=EntryPoint.Parse<Project>(JsonSerializer.SerializeToUtf8Bytes(moved,EntryPoint.Json));
                Check(saved.Layout!.Center(network.Links[0])==new Spot(700,300));
                Check(EntryPoint.Calculate(saved).DesignSha256==EntryPoint.Calculate(p with {Layout=null}).DesignSha256);
                Check(p.Layout.Nodes[network.Nodes[0].Id]!=layout.Nodes[network.Nodes[0].Id]);
                layout.Nodes.Clear();
                try {Drafts.Prepare(moved);throw new Exception("Stale node references accepted");}
                catch(InvalidDataException) {}
            }
        });
    }
}
