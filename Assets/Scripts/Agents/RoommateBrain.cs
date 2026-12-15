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
    /// Finished without doing the job (the scripted baseline stops when its gripper closes on nothing).
    public bool Failed { get; protected set; }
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
        DrinkDone = false; Finished = false; Failed = false; FailedPickups = 0; Replans = 0;
        CleanupRequested = false; StartTime = Time.time; EndTime = -1f; CurrentAction = "starting";
        Speech = null; SpeechTime = -100f;
        body.Collisions = 0;
        ClearCommands();
    }

    protected void Say(string action) { CurrentAction = action; }

    /// What the robot last said out loud (shown as a speech bubble above it for a few seconds).
    public string Speech { get; private set; }
    public float SpeechTime { get; private set; } = -100f;
    public void Speak(string line) { Speech = Plain.Sentence(line); SpeechTime = Time.time; }

    /// Where this roommate believes the cup is, and in what state (the presentation view shows this next to the truth).
    public virtual string BelievedCupLocation { get { var r = WS.Get(cup.id); return r != null ? r.location : null; } }
    public string BelievedCupState => BelievedCupStatus;

    protected void Finish(string why)
    {
        Finished = true; EndTime = Time.time; CurrentAction = why;
        body.Stop(); body.EndReach(); body.SetHandOverride(null);
        WS.AddLog($"roommate: {why}");
        Speak(why.Split('(')[0]);
    }

    protected void Fail(string why) { Failed = true; Finish(why); }
}
