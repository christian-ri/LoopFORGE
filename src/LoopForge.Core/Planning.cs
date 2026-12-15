namespace LoopForge.Core;

public sealed record TaskSpec(string Id, string Phase, string Title, string[] Components, string[] Requires);
public sealed record WorkPlan(int SchemaVersion, string Origin, TaskSpec[] Tasks);
public sealed record WorkItem(TaskSpec Definition, int Stage, Status Inspection, Flow[] Calculated);
public sealed record WorkSchedule(Status Status, WorkItem[] Items, string[] Unassigned, bool Blocked = true, string[]? Reasons = null);

public static class Planning
{
    public static WorkSchedule Schedule(WorkPlan plan, Solution solved)
    {
        var links = solved.Links.ToDictionary(f => f.Id);
        if (plan.SchemaVersion != 1 || string.IsNullOrWhiteSpace(plan.Origin) ||
            plan.Tasks is not { Length: > 0 and <= 1000 } ||
            plan.Tasks.Any(t => t == null || !Validation.Key(t.Id) || string.IsNullOrWhiteSpace(t.Title) ||
                t.Phase is not ("construction" or "inspection" or "commissioning") ||
                t.Components is not { Length: > 0 } || t.Components.Any(c => !links.ContainsKey(c)) ||
                t.Requires == null || t.Requires.Any(id => !plan.Tasks.Any(other => other?.Id == id))) ||
            plan.Tasks.DistinctBy(t => t.Id).Count() != plan.Tasks.Length)
            throw new EngineeringException(Status.INVALID_INPUT, "tasks.references", "Check work IDs, phases, components and prerequisites.");

        var output = new List<WorkItem>();
        var done = new HashSet<string>();
        for (int stage = 1; done.Count < plan.Tasks.Length; stage++)
        {
            var ready = plan.Tasks.Where(t => !done.Contains(t.Id) && t.Requires.All(done.Contains)).ToArray();
            if (ready.Length == 0)
                throw new EngineeringException(Status.INVALID_INPUT, "tasks.cycle", "Cyclic work dependencies. Review prerequisites.");
            foreach (var task in ready)
            {
                output.Add(new(task, stage, Status.NOT_VERIFIED, task.Components.Select(id => links[id]).ToArray()));
                done.Add(task.Id);
            }
        }
        return new(Status.REVIEW_REQUIRED, [.. output], [.. links.Keys.Except(plan.Tasks.SelectMany(t => t.Components))]);
    }
}
