namespace LoopForge.Core;

public record FieldAssembly(string Reference,double ConductivityWMK,double AboveAxisM,double BelowAxisM,
    double PipeConductanceWMK,double FilmM2KW,double LowerM2KW,int Columns,int Rows,int DepthSteps,
    double PeakToleranceK,double EnergyToleranceW);
public record FieldMesh(int Columns,int Rows,int Layers,double[] SurfaceK,double ReturnK,double WaterW,
    double UsefulW,double LowerW,int Iterations)
{
    public double PeakK=>SurfaceK.Max();
    public double MinimumK=>SurfaceK.Min();
    public double ResidualW=>WaterW-UsefulW-LowerW;
}
public record FieldCheck(string CircuitId,string Source,Status Status,FieldMesh Coarse,FieldMesh Fine,double LimitK)
{
    public FieldAssembly? Assembly {get;init;}
    public bool SolvedFlow {get;init;}
    public double FlowM3S {get;init;}
    public double PeakChangeK=>Math.Abs(Fine.PeakK-Coarse.PeakK);
    public double HeatChangeW=>Math.Max(Math.Abs(Fine.UsefulW-Coarse.UsefulW),Math.Abs(Fine.LowerW-Coarse.LowerW));
}

// UFH-007. Homogeneous 3D slab, prescribed interface conductance, adiabatic sides.
// Thermal check only. Never add these fluxes to the assembly characteristic.
public static class SurfaceField
{
    static void Check(bool ok)
    {
        if(!ok)throw new EngineeringException(Status.INVALID_INPUT,"field.inputs","Check assembly, routed path, mesh and boundary values.");
    }

    public static FieldCheck Evaluate(FloorRun run,FieldAssembly a,double limitK,double flowM3S,CancellationToken cancel=default)
    {
        var input=run.SurfaceCalculation?.Case.Input??throw new InvalidDataException("Missing circuit inputs.");
        var panel=run.Panel;
        Check(a.Columns is >=2 and <=48&&a.Rows is >=2 and <=48&&a.DepthSteps is >=1 and <=8&&
            !string.IsNullOrWhiteSpace(a.Reference)&&input.Properties==null&&
            new[]{flowM3S,input.Fluid.DensityKgM3,input.Fluid.HeatCapacityJKgK,input.SupplyK,input.RoomK,input.BelowK,
                panel.Width,panel.Height,limitK,a.ConductivityWMK,a.PipeConductanceWMK,a.FilmM2KW,a.LowerM2KW,
                a.PeakToleranceK,a.EnergyToleranceW}.All(Validation.Positive)&&
            input.Characteristic.CoverM2KW>=0&&double.IsFinite(a.AboveAxisM+a.BelowAxisM)&&
            Math.Min(a.AboveAxisM,a.BelowAxisM)>input.Characteristic.PipeOutsideM/2&&
            run.Coil.Segments.Length is >0 and <=4000);
        double rate=flowM3S*input.Fluid.DensityKgM3*input.Fluid.HeatCapacityJKgK;
        Check(Validation.Positive(rate));
        var coarse=Solve(1);var fine=Solve(2);
        var trial=new FieldCheck(run.Id,a.Reference,Status.REVIEW_REQUIRED,coarse,fine,limitK);
        return trial with {Status=trial.PeakChangeK>a.PeakToleranceK||trial.HeatChangeW>a.EnergyToleranceW
            ?Status.NON_CONVERGED:fine.PeakK>limitK?Status.INFEASIBLE:Status.REVIEW_REQUIRED};

        FieldMesh Solve(int refinement)
        {
            int nx=a.Columns*refinement,ny=a.Rows*refinement,plane=nx*ny,m=a.DepthSteps*refinement,layers=m*2+1;
            double dx=panel.Width/nx,dy=panel.Height/ny,area=dx*dy,lambda=a.ConductivityWMK;
            double dzTop=a.AboveAxisM/m,dzBottom=a.BelowAxisM/m;
            double up=area/(input.Characteristic.CoverM2KW+a.FilmM2KW),down=area/a.LowerM2KW;
            var passes=new List<(int Cell,double Length)>();
            double path=0;
            Point? previous=null;
            foreach(var segment in run.Coil.Segments)
            {
                var start=segment.Start;var end=segment.End;
                Check(previous==null||previous==start);
                previous=end;
                double chord=BuildingGeometry.Distance(start,end);
                double radius=segment.RadiusM;
                Check(Validation.Positive(chord)&&radius>=0&&(radius==0||Math.Abs(2*radius-chord)<1e-8));
                double length=radius==0?chord:Math.PI*radius;
                path+=length;
                double samples=Math.Ceiling(8*length/Math.Min(dx,dy));
                Check(samples<=100000);
                for(int j=0;j<samples;j++)
                {
                    double t=(j+.5)/samples;
                    double x=start.X+t*(end.X-start.X),y=start.Y+t*(end.Y-start.Y);
                    if(radius>0)
                    {
                        double angle=Math.Atan2(start.Y-end.Y,start.X-end.X)+(segment.Clockwise?1:-1)*t*Math.PI;
                        x=(start.X+end.X)/2+radius*Math.Cos(angle);
                        y=(start.Y+end.Y)/2+radius*Math.Sin(angle);
                    }
                    x-=panel.X;y-=panel.Y;
                    Check(x>=0&&x<panel.Width&&y>=0&&y<panel.Height);
                    int cell=(int)(y/dy)*nx+(int)(x/dx);
                    if(passes.Count>0&&passes[^1].Cell==cell)passes[^1]=(cell,passes[^1].Length+length/samples);
                    else passes.Add((cell,length/samples));
                }
            }
            Check(Math.Abs(path-run.Coil.LengthM)<1e-7);
            var conductance=new double[plane];
            var stream=passes.Select(p=>{
                double g=-rate*double.ExpM1(-a.PipeConductanceWMK*p.Length/rate);
                conductance[p.Cell]+=g;
                return (p.Cell,G:g);
            }).ToArray();
            var inlet=new double[plane];
            var slab=Enumerable.Repeat(input.RoomK,plane*layers).ToArray();
            // The first and last nodes lie on the slab faces. Half control volumes at these nodes.
            for(int iteration=1;iteration<=12000;iteration++)
            {
                cancel.ThrowIfCancellationRequested();
                double water=input.SupplyK;
                Array.Clear(inlet);
                foreach(var (cell,g) in stream)
                {
                    inlet[cell]+=g*water;
                    water-=g*(water-slab[m*plane+cell])/rate;
                }
                double change=0;
                for(int k=0;k<layers;k++)
                {
                    double prior=k==0?0:k<=m?dzTop:dzBottom,next=k==layers-1?0:k<m?dzTop:dzBottom;
                    double height=(prior+next)/2,gx=lambda*dy*height/dx,gy=lambda*dx*height/dy;
                    for(int i=0;i<plane;i++)
                    {
                        int index=k*plane+i;
                        double g=0,sum=0;
                        void Add(double value,double factor){sum+=factor*value;g+=factor;}
                        if(i%nx!=0)Add(slab[index-1],gx);
                        if(i%nx!=nx-1)Add(slab[index+1],gx);
                        if(i>=nx)Add(slab[index-nx],gy);
                        if(i<plane-nx)Add(slab[index+nx],gy);
                        if(k==0)Add(input.RoomK,up);else Add(slab[index-plane],lambda*area/prior);
                        if(k==layers-1)Add(input.BelowK,down);else Add(slab[index+plane],lambda*area/next);
                        if(k==m){g+=conductance[i];sum+=inlet[i];}
                        double value=sum/g;
                        change=Math.Max(change,Math.Abs(value-slab[index]));
                        slab[index]=value;
                    }
                }
                if(change>1e-9)continue;
                double output=0,loss=0;
                for(int i=0;i<plane;i++)
                {
                    output+=up*(slab[i]-input.RoomK);
                    loss+=down*(slab[(layers-1)*plane+i]-input.BelowK);
                }
                double heat=rate*(input.SupplyK-water);
                if(!double.IsFinite(heat+output+loss)||Math.Abs(heat-output-loss)>1e-5)continue;
                return new(nx,ny,layers,slab.Take(plane).Select(t=>input.RoomK+
                    (t-input.RoomK)*up*a.FilmM2KW/area).ToArray(),water,heat,output,loss,iteration);
            }
            throw new EngineeringException(Status.NON_CONVERGED,"field.closure","Slab iteration did not reach energy closure.");
        }
    }
}
