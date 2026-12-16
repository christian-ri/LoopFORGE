namespace LoopForge.Desktop;

internal sealed class EditHistory<T> where T : class
{
    readonly List<T> past = [];
    readonly List<T> future = [];

    public bool CanUndo => past.Count != 0;
    public bool CanRedo => future.Count != 0;

    public void Record(T previous)
    {
        if (past.Count == 100) past.RemoveAt(0);
        past.Add(previous);
        future.Clear();
    }

    public T? Move(T current, bool forward)
    {
        var source = forward ? future : past;
        if (source.Count == 0) return null;
        var next = source[^1];
        source.RemoveAt(source.Count - 1);
        (forward ? past : future).Add(current);
        return next;
    }

    public void Clear()
    {
        past.Clear();
        future.Clear();
    }
}
