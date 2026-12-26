using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;

namespace LoopForge.Tests;

internal static partial class Program
{
    static FloorBuilding TemperatureFixture()
    {
        var box=new PlanBox(0,0,3,2);
        var r=new FloorRoom("R","Room",[box],[],[],20,3,0,"Tile",.01,29,box.Center){
            ExternalLoad=new(200,"Synthetic"),LoadInputs=new(0,0,"Synthetic"),
            Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(1,false,1,.6,.1)}};
        // 2 kPa constant head, two 1 m x 20 mm legs and two 10^12 quadratic losses.
        // Kv=3600 q sqrt(100000/(2000 - 2*10^12 q² - 256 mu q/(pi D^4))).
        return BuildingFloor.Empty("Synthetic") with {Rooms=[r],FlowC=45,ReturnC=35,Fluid=new(1000,.001,4000),
            Site=new("Synthetic","","Deutschland","Test",true),OutsideC=-10,
            Distribution=new("Synthetic",2000,0,1e12,500,.001,.02,0,0,0,0,
                [new("A",.1289849246900971),new("B",.1624351062775285)],[]),
            DistributionLeads=[new("EG","R-HK01",1,1)]};
    }

    static void TemperatureCases(Action<string,Action> test)
    {
        var p=TemperatureFixture();
        var original=new TemperaturePair(45,35);
        var lower=new TemperaturePair(44,36);
        var band=new HeatPumpBand(-10,45,34,36,150,300,4e-6,7e-6,1900,2100,4,.5);
        var map=new HeatPumpMap("Synthetic","Tester","Synthetic fixed speed",p.Fluid,true,true,true,
            [band,band with {SupplyC=44,MaxReturnC=37,Cop=3}]);
        test("RAD-07 Independent 200 W emitter curve, discrete settings, COP and hydraulic power",()=>{
            var result=TemperatureSearch.Compare(p,new([lower,original,lower,new(43,35),new(60,60)],map));
            Check(result.Trials.Length==4 && result.Trials[0].Baseline && result.Trials.Count(x=>x.Eligible)==2,
                string.Join(" / ",result.Trials.Select(x=>x.Problem)));
            Check(result.LowestSupply==lower && result.LeastElectricity==original && result.Pareto.Length==2);
            // 10 W/K arithmetic curve at 200 W requires mean 40 °C. 45/35 and 44/36 give
            // 18 and 22.5 l/h. 43/35 has only 190 W at design. No capacity credit for the 10 W deficit.
            var a=result.Trials[0];
            var b=result.Trials[1];
            Near(a.Storeys.Single().FlowM3S,5e-6,1e-12);
            Near(b.Storeys.Single().FlowM3S,6.25e-6,1e-12);
            Near(a.Storeys.Single().MixedReturnC,35,1e-6);
            Near(b.Storeys.Single().MixedReturnC,36,1e-6);
            Near(a.Storeys.Single().HeatW,200,1e-5);
            Near(a.Electricity!.TotalW,50.02,1e-5);
            Near(b.Electricity!.TotalW,200d/3+.025,1e-5);
            Check(result.Trials[2].Problem!.Contains("10") && result.Approval==Status.NOT_VERIFIED);
            var chosen=TemperatureSearch.Select(p,result,lower);
            Check(chosen.FlowC==44 && chosen.ReturnC==36 && p.FlowC==45);
            foreach(var pair in new[]{(p with {OutsideC=-11},lower),(p,new TemperaturePair(43,35))})
            {
                try{TemperatureSearch.Select(pair.Item1,result,pair.Item2);throw new Exception("Stale or failed candidate applied.");}
                catch(InvalidDataException){}
            }
        });
        test("RAD-07 Missing, ambiguous and out-of-envelope plant data never get efficiency credit",()=>{
            Check(TemperatureSearch.Range(original,43,.5).SequenceEqual([original,new(44.5,34.5),new(44,34),new(43.5,33.5),new(43,33)]));
            try{TemperatureSearch.Range(original,28,.25);throw new Exception("Unbounded search accepted.");}
            catch(InvalidDataException){}
            var technical=TemperatureSearch.Compare(p,new([lower]));
            Check(technical.LeastElectricity==null && technical.LowestSupply==lower && technical.Trials.All(t=>t.Electricity==null));
            foreach(var excluded in new[]{band with {OutsideC=-9},band with {MaxHeatW=199},band with {MinHeadPa=2001},
                band with {MinFlowM3S=6e-6},band with {MinReturnC=35.1}})
            {
                var result=TemperatureSearch.Compare(p,new([original],map with {Bands=[excluded]}));
                Check(result.LowestSupply==null && result.LeastElectricity==null && !result.Trials.Single().Eligible);
            }
            Check(TemperatureSearch.Compare(p,new([original],map with {Bands=[band,band]})).LeastElectricity==null);
            foreach(var invalid in new[]{map with {ExcludesCirculator=false},map with {UseAuthorized=false},
                map with {Bands=[band with {CirculatorEfficiency=0}]},map with {Fluid=p.Fluid with {DensityKgM3=999}}})
            {
                try{TemperatureSearch.Compare(p,new([lower],invalid));throw new Exception("Invalid map accepted.");}
                catch(InvalidDataException){}
            }
            var weak=p with {Distribution=p.Distribution! with {CapacityW=100}};
            Check(TemperatureSearch.Compare(weak,new([lower])).LowestSupply==null);
            Check(TemperatureSearch.Compare(p with {DistributionLeads=null},new([lower])).LowestSupply==null);
            try{TemperatureSearch.Compare(p,new([lower]),new CancellationToken(true));throw new Exception("Cancelled study ran.");}
            catch(OperationCanceledException){}
        });
        test("RAD-07 Size one plant at combined electrical and hydraulic duty only on explicit request",()=>{
            var building=ParallelFixture();
            var common=band with {MinHeatW=350,MaxHeatW=450,MinFlowM3S=9e-6,MaxFlowM3S=11e-6};
            var request=new TemperatureRequest([original],map with {Bands=[common]});
            Check(TemperatureSearch.Compare(building,request).LeastElectricity==null);
            var report=TemperatureSearch.Compare(building,request with {ParallelStoreys=true});
            var row=report.Trials.Single();
            Check(row.Eligible && row.Storeys.Length==1 && report.ParallelStoreys,row.Problem??"Shared source missing");
            Near(row.Electricity!.TotalW,100.0415,1e-5);
            Near(row.Storeys.Single().FlowM3S,10e-6,1e-12);
            Check(TemperatureSearch.Compare(building,new([original],map){ParallelStoreys=true}).LeastElectricity==null);
            try{TemperatureSearch.Compare(p,request with {ParallelStoreys=true});throw new Exception("Invalid topology accepted.");}
            catch(InvalidDataException){}
        });
        test("RAD-07 CLI comparison omits local map and retains input digest",()=>{
            var dir=Directory.CreateTempSubdirectory();
            try
            {
                string Put<T>(string name,T data)
                {
                    var path=Path.Combine(dir.FullName,name);
                    File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(data,Engine.Json));
                    return path;
                }
                var path=Path.Combine(dir.FullName,"result.json");
                Check(Engine.Execute(["temperatures",Put("project.lpfg",p),Put("map.heatpump.json",new TemperatureRequest([lower],map)),path])==0);
                var result=Engine.Parse<TemperatureComparison>(File.ReadAllBytes(path));
                Check(result.MapRevision?.Length==64 && result.ProjectRevision.Length==64 && result.LeastElectricity==original);
                Check(!File.ReadAllText(path).Contains("circulatorEfficiency"));
            }
            finally{dir.Delete(true);}
        });
    }
}
