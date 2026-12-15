using UnityEngine;

/// Shared bookkeeping for the two roommate controllers (state-driven BT vs scripted baseline).
/// Typed language commands are handled in RoommateBrain.Commands.cs.
public abstract partial class RoommateBrain : MonoBehaviour
{
    public RoommateBody body;
    public Cup cup;

    public abstract string AgentName { get; }
    public string CurrentAction { get; protected set; } = "—";

    [HideInInspector] public bool CleanupRequested;
    [HideInInspector] public bool AutonomousCleanup = true;

    public bool DrinkDone { get; protected set; }
    public bool Finished { get; protected set; }
    public int FailedPickups { get; protected set; }
    public int Replans { get; protected set; }
    public float StartTime { get; private set; }
    public float EndTime { get; private set; } = -1f;
    public float Elapsed => (Finished ? EndTime : Time.time) - StartTime;

    protected WorldState WS => WorldState.I;
    protected Vector3 Up(Vector3 p, float h = 0.06f) => p + Vector3.up * h;

    /// Cleanup starts when you ask, or (autonomous mode) as soon as you are out of view.
    protected bool CleanupTriggered => CleanupRequested || (AutonomousCleanup && !WS.PlayerHome);

    public virtual void BeginEpisode()
    {
        DrinkDone = false; Finished = false; FailedPickups = 0; Replans = 0;
        CleanupRequested = false; StartTime = Time.time; EndTime = -1f; CurrentAction = "start";
        body.Collisions = 0;
        ClearCommands();
    }

    protected void Say(string action) { CurrentAction = action; }

    protected void Finish(string why)
    {
        Finished = true; EndTime = Time.time; CurrentAction = why;
        body.Stop(); body.EndReach(); body.SetHandOverride(null);
        WS.AddLog($"roommate: {why}");
    }
}
