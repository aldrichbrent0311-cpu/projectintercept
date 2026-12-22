using ProjectIntercept.Config;
using ProjectIntercept.Discord;
using ProjectIntercept.Game;
using ProjectIntercept.Supervision;
using ProjectIntercept.Watcher;

namespace ProjectIntercept.App;

/// <summary>Everything that runs after START: supervisor (which starts the fill), Discord bots, optional Claude Code watcher.</summary>
public sealed class Engine
{
    readonly FillHost _fill = new(); Thread _thread; CancellationTokenSource _cts;

    public bool Running => _thread is { IsAlive: true };
    public bool Stopping => Running && _cts.IsCancellationRequested;

    public void Start(Settings s)
    {
        if (Running) return;   // never two copies driving the mouse
        GoalList.EnsureFile(); RunControl.Init(); RunControl.Paused = RunControl.RestartRequested = AppState.AbortRequested = AppState.NotAtDoor = false;
        _cts = new CancellationTokenSource(); var ct = _cts.Token;
        _thread = new Thread(() =>
        {
            try { new Supervisor(_fill, s).Run(ct); }
            finally { _cts.Cancel(); _fill.Stop(); Input.ReleaseAll(); ClaudeWatcher.Stop(); RunControl.Act("stopped"); }   // also reached through the End key
        }) { IsBackground = true, Name = "supervisor" };
        _thread.Start();
        if (s.Discord.Ready) { _ = Task.Run(() => new StatusBot(s, _fill).RunAsync(ct)); _ = Task.Run(() => new SlashBot(s).RunAsync(ct)); }
        if (s.UseClaudeWatcher && !ClaudeWatcher.IsConnected() && ClaudeWatcher.Launch() is { } err) Log.Event(err);
    }

    public void Stop() { if (Running) _cts.Cancel(); }

    /// <summary>Closing the window: give the threads a moment, let go of any held key, then end the process whatever they are doing.</summary>
    public void Kill()
    {
        if (Running) { _cts.Cancel(); _thread.Join(2000); Input.ReleaseAll(); }
        ClaudeWatcher.Stop(); Environment.Exit(0);
    }
}
