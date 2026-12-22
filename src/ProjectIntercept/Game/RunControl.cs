using ProjectIntercept.Native;

namespace ProjectIntercept.Game;

public sealed class AbortedException : Exception { public AbortedException(string m) : base(m) { } }

/// <summary>
/// Shared run switches: pause (F7 / button), abort (End key), restart request, the "doing now" line and the anti-idle timer.
/// Every input call goes through <see cref="StopCheck"/>, so End always aborts and Pause always holds, whichever thread is driving the mouse.
/// </summary>
public static class RunControl
{
    public static volatile bool Paused;
    public static volatile bool RestartRequested;
    public static string Action { get; private set; } = "idle";
    public static DateTime LastAntiIdle { get; private set; }
    public static int AntiIdleMinutes = 10;

    [ThreadStatic] static CancellationToken _token;
    static int _lastIdleTick = Environment.TickCount;
    static int _lastPos = -1;

    /// <summary>Called once at the start of every worker thread: that thread stops when this token is cancelled.</summary>
    public static void Bind(CancellationToken token) => _token = token;

    public static void Act(string text) => Action = text;

    /// <summary>Recovery input must not trigger the anti-idle chat.</summary>
    public static void Touch() => _lastIdleTick = Environment.TickCount;

    public static void Init() => Win32.Pressed(Win32.VK_F7);   // clear the stale "pressed since last call" bit so F7 does not auto-pause on start

    /// <summary>Stop only (no pause, no anti-idle): for a walk, which must not be interrupted half way for anything else.</summary>
    public static void ThrowIfStopped()
    {
        if (_token.IsCancellationRequested) throw new OperationCanceledException();
        if (Win32.IsDown(Win32.VK_END)) throw new AbortedException("ABORTED (End key)");
    }

    public static void StopCheck()
    {
        ThrowIfStopped();
        if (Win32.Pressed(Win32.VK_F7)) Paused = !Paused;                       // F7 toggles pause
        if (!Paused && Environment.TickCount - _lastIdleTick > AntiIdleMinutes * 60_000) AntiIdle();
        if (Paused) HoldWhilePaused();
    }

    static void AntiIdle()
    {
        _lastIdleTick = Environment.TickCount; LastAntiIdle = DateTime.Now;
        var was = Action;
        Roblox.LogHealth("anti-idle start");
        Act("ANTI-IDLE: focus Roblox, SPACE, then chat \"hi\"");
        Input.Press("SPACE"); Input.Press("/"); Input.Press("H"); Input.Press("I"); Input.Press("ENTER");
        Thread.Sleep(12_000);                                                   // the chat panel covers the menu tabs for ~10 s after sending
        Roblox.LogHealth("anti-idle done (SPACE + chat hi sent)"); Act(was);
    }

    static void HoldWhilePaused()
    {
        var was = Action; Act("PAUSED - press F7 or Resume in the status window");
        while (Paused)
        {
            if (_token.IsCancellationRequested) throw new OperationCanceledException();
            if (Win32.IsDown(Win32.VK_END)) throw new AbortedException("ABORTED (End key)");
            if (Win32.Pressed(Win32.VK_F7)) Paused = false;
            if (RestartRequested) Paused = false;                               // RESTART also un-pauses, otherwise it would hang here
            Thread.Sleep(200);
        }
        Act("resuming: refocusing Roblox");
        Roblox.Focus(); if (_lastPos >= 0) Input.MoveTo(_lastPos >> 16, _lastPos & 0xFFFF);
        Act(was);
    }

    internal static void RememberPos(int x, int y) => _lastPos = (x << 16) | (y & 0xFFFF);

    /// <summary>Sleeps while staying abortable and pausable.</summary>
    public static void Nap(int ms)
    {
        if (ms >= 2000) Act($"WAIT {ms / 1000}s - letting the build queue drain (no input)");
        var end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end) { StopCheck(); FillStatus.Touch(); Thread.Sleep((int)Math.Clamp(end - Environment.TickCount64, 1, 200)); }
    }
}
