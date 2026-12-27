namespace LoopForge.Core;

// HYD-009/010. Tag the pump discharge, dilute at perfectly mixed nodes and
// remove the tag at every emitter or other pump. No path is counted twice.
public static class BypassReview
{
    public static double ReturningM3S(Network network,Pump pump,IReadOnlyDictionary<string,Flow> solved)
    {
        if(solved[pump.Id].FlowM3S<=0)
            throw new EngineeringException(Status.INSUFFICIENT_DATA,"bypass.direction","Positive discharge required.",pump.Id);
        var incoming=network.Nodes.ToDictionary(n=>n.Id,_=>new List<(Link Edge,string From,double Q)>());
        foreach(var edge in network.Links)
        {
            double q=solved[edge.Id].FlowM3S;
            if(q>0)incoming[edge.To].Add((edge,edge.From,q));
            if(q<0)incoming[edge.From].Add((edge,edge.To,-q));
        }
        var fraction=new Dictionary<string,double>();
        var visiting=new HashSet<string>();
        double At(string id)
        {
            if(fraction.TryGetValue(id,out double value))return value;
            if(!visiting.Add(id)||incoming[id].Count==0)
                throw new EngineeringException(Status.INSUFFICIENT_DATA,"bypass.loop","Ambiguous passive circulation.",id);
            double marked=0,total=0;
            foreach(var (e,from,q) in incoming[id])
            {
                total+=q;
                if(e.Id==pump.Id)marked+=q;
                else if(e is not (Pump or Emitter))marked+=q*At(from);
            }
            visiting.Remove(id);
            return fraction[id]=marked/total;
        }
        return solved[pump.Id].FlowM3S*At(pump.From);
    }
}
