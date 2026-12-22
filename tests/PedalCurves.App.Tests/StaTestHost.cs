using System.Collections.Concurrent;
using System.IO;
using System.Windows;

namespace PedalCurves.App.Tests;

/// <summary>One persistent STA thread with a single WPF <see cref="Application"/> for every UI test.</summary>
internal static class StaTestHost
{
    private static readonly BlockingCollection<Action> Queue = new();
    private static readonly Thread StaThread = CreateThread();

    private static Thread CreateThread()
    {
        var thread = new Thread(Loop) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    private static void Loop()
    {
        EnsureApplication();
        foreach (Action job in Queue.GetConsumingEnumerable())
        {
            try { job(); } catch { /* jobs capture their own failures */ }
        }
    }

    public static Application EnsureApplication()
    {
        if (Application.Current is not null)
        {
            return Application.Current;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        _ = System.Reflection.Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "PedalCurves.dll"));
        foreach (string path in new[]
        {
            "pack://application:,,,/PedalCurves;component/Resources/Colors.xaml",
            "pack://application:,,,/PedalCurves;component/Resources/Typography.xaml",
            "pack://application:,,,/PedalCurves;component/Resources/Controls.xaml",
        })
        {
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(path, UriKind.Absolute) });
        }

        return app;
    }

    public static void Run(Action body)
    {
        _ = StaThread;
        Exception? failure = null;
        using var done = new ManualResetEventSlim();
        Queue.Add(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ex; }
            finally { done.Set(); }
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(120)), "STA test host job timed out");
        Assert.True(failure is null, failure?.ToString());
    }
}

[CollectionDefinition("WpfSta", DisableParallelization = true)]
public sealed class WpfStaCollection;
