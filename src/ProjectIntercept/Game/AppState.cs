namespace ProjectIntercept.Game;

/// <summary>Small bag of shared facts the supervisor publishes and the Discord embed / status window show.</summary>
public static class AppState
{
    public static volatile string RecoveryText = "idle";
    public static volatile string NeedsHuman;            // set while a person is needed; null otherwise
    public static DateTime Heartbeat;                    // supervisor loop is alive
    public static volatile bool NotAtDoor;               // the menu opens a little further from the door than the game lets you build: walk there again
    public static volatile string LastOutage;
    public static volatile bool InternetUp = true;
    public static volatile bool AbortRequested;          // End key
}
