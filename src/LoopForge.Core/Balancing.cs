namespace LoopForge.Core;

public static class Balancing
{
    public static Study Run(Network n, bool balance)
    {
        Validation.Check(n);
        if (!balance)
        {
            var initial = NetworkSolver.Solve(n);
            return new(Status.FEASIBLE, initial, initial, 0, []);
        }
        var valves = n.Links.OfType<Valve>().ToArray();
        var emitters = n.Links.OfType<Emitter>().ToArray();
        if (valves.Length == 0 || emitters.Length == 0 || emitters.Any(e => e.Design == null) ||
            n.TargetTolerance is not double tolerance)
            throw new EngineeringException(Status.INSUFFICIENT_DATA, "balance.targets",
                "Provide valves, a load and temperature difference for every emitter, and a relative tolerance.");

        int count = 1;
        foreach (var valve in valves)
        {
            count *= valve.Settings.Length;
            if (count > 4096)
                throw new EngineeringException(Status.NO_SOLUTION_FOUND, "balance.limit",
                    "Reduce the search to at most 4096 combinations.");
        }
        Network? best = null;
        Solution? baseline = null;
        var issues = new List<Diagnostic>();
        double score = double.PositiveInfinity;
        int failed = 0, rejected = 0;
        for (int i = 0; i < count; i++)
        {
            int index = i;
            Link Choose(Link e)
            {
                if (e is not Valve v) return e;
                var selected = v.Settings[index % v.Settings.Length];
                index /= v.Settings.Length;
                return v with { Selected = selected.Name };
            }
            var trial = n with { Links = n.Links.Select(Choose).ToArray() };
            bool initial = trial.Links.OfType<Valve>().Select(v => v.Selected)
                .SequenceEqual(valves.Select(v => v.Selected));
            try
            {
                var solution = NetworkSolver.Solve(trial);
                if (initial) baseline = solution;
                double candidate = solution.MaxRelativeError;
                if (candidate < score || (initial && candidate == score))
                {
                    best = trial;
                    score = candidate;
                }
            }
            catch (EngineeringException ex) when (ex.Issue.Status is Status.NON_CONVERGED or Status.INFEASIBLE)
            {
                if (ex.Issue.Status == Status.NON_CONVERGED) failed++;
                else rejected++;
                if (initial) issues.Add(ex.Issue with { Code = "baseline." + ex.Issue.Code,
                    Message = "Initial settings only. " + ex.Message });
            }
        }
        if (best == null)
            throw new EngineeringException(failed > 0 ? Status.NO_SOLUTION_FOUND : Status.INFEASIBLE,
                "balance.exhausted", $"Attempted {count}, rejected {rejected}, unresolved {failed}. {issues.FirstOrDefault()?.Message}");
        var result = NetworkSolver.Solve(best);
        if (failed > 0) issues.Add(new(Status.NON_CONVERGED, "balance.skipped",
            $"{failed} candidates could not be resolved. Check model conditioning."));
        var status = score <= tolerance ? Status.FEASIBLE :
            failed > 0 ? Status.NO_SOLUTION_FOUND : Status.INFEASIBLE;
        foreach (var flow in result.Links.Where(f => Math.Abs(f.RelativeError ?? 0) > tolerance))
            issues.Add(new(status, "balance.deviation", FormattableString.Invariant(
                $"Relative error {flow.RelativeError:P3} exceeds {tolerance:P3}. Review pump head and available settings."), flow.Id));
        return new(status, baseline, result, count, issues.ToArray(), rejected, failed);
    }
}
