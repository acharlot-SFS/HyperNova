using System.Collections.Concurrent;

namespace Nova.Engine.Windows;

/// <summary>
/// One single-threaded-apartment thread for the clipboard and shell COM objects.
/// </summary>
public static class StaThread
{
    private static readonly BlockingCollection<Action> Work = [];
    private static readonly Thread Thread = Start();

    private static Thread Start()
    {
        var thread = new Thread(() =>
        {
            foreach (var action in Work.GetConsumingEnumerable()) action();
        })
        { IsBackground = true, Name = "Nova STA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    public static T Run<T>(Func<T> function)
    {
        if (System.Threading.Thread.CurrentThread == Thread) return function();

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Work.Add(() =>
        {
            try { done.SetResult(function()); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task.GetAwaiter().GetResult();
    }

    public static void Run(Action action) => Run(() =>
    {
        action();
        return true;
    });
}
