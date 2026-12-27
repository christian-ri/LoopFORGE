using LoopForge.Core;

namespace LoopForge.Tests;

// Shared by the portable geometry test and the optional Revit 2027 lab only.
internal static class EquipmentFixture
{
    internal static FloorBuilding Mixed(string document,string level)
    {
        var layout=BuildingLayout.Default();
        layout=layout with {Levels=[layout.Levels[0] with {CircuitBoundary=new(8,1,"Synthetic water path")
            {WaterReferencedWithInsulatedLeads=true}}]};
        var box=new PlanBox(0,0,4,3);
        var room=new FloorRoom("R","Synthetic",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
        {
            Heating=new(.5,new("Demo","Synthetic",3000,50,1,1,60,1e12)){Layout=new(1,true,1,.6,.1)},
            Exchange=new("Synthetic black enclosure",0,1,293.15,false),
            SurfaceCharacteristics=[new("Synthetic UFH-10","Fixture",.15,.012,.016,.01,10,40,1,1,40)],
            ExternalLoad=new(1200,"Synthetic")
        };
        return BuildingFloor.Empty("Synthetic") with {Rooms=[room],Layout=layout,Site=new("Synthetic","","Deutschland","Synthetic",true),
            SourceDocument=document,EnvelopeSource=new(level,[],[],[]),
            Manifold=new(-1,1),Distribution=new("Synthetic",16000,1e10,1e10,5000,.1,.02,0,0,0,1e10,[new("A",1)],[new("B",1)])};
    }
}
