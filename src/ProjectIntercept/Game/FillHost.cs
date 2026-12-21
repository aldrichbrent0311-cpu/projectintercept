namespace ProjectIntercept.Game;

/// <summary>Runs the <see cref="Filler"/> on its own thread so the supervisor can start, stop and restart it.</summary>
public sealed class FillHost
{
    Thread _thread; CancellationTokenSource _cts;
    public DateTime StartedAt { get; private set; }
    public string LastError { get; private set; }
    public bool Alive => _thread is { IsAlive: true };

    public void Start(FillerOptions options = null)
    {
        Stop(); LastError = null; _cts = new CancellationTokenSource(); var token = _cts.Token;
        _thread = new Thread(() =>
        {
            RunControl.Bind(token);
            try { new Filler(options).Run(); }
            catch (OperationCanceledException) { }
            catch (AbortedException e) { AppState.AbortRequested = true; Log.Event(e.Message); }
            catch (Exception e) { LastError = e.Message; }
        }) { IsBackground = true, Name = "fill" };
        StartedAt = DateTime.Now; _thread.Start();
    }

    public void Stop()
    {
        _cts?.Cancel();
        _thread?.Join(20_000);   // a thread stuck in a long wait is abandoned (background thread) rather than blocking the supervisor
        _thread = null;
    }
}
