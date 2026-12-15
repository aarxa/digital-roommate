using System.Collections.Generic;
using LookAtThat;
using UnityEngine;

/// What happened when the roommate carried out one typed command (shown in the HUD, written by the eval).
public class CommandOutcome
{
    public ActionCommand Command;
    public bool Success;
    public bool Deferred;              // Clean: handed to the cleanup routine, judged when that finishes
    public string Detail = "";
    public float Seconds;
    public float AimErrorDeg = -1f;    // look / point / find: INTENDED aim error, between where it meant to aim (its belief) and the object
    public float GazeErrorDeg = -1f;   // look / point / find: ACTUAL gaze error, the head's forward direction (settled) vs. head → object
    public float PointErrorDeg = -1f;  // point / find: ACTUAL pointing error, the shoulder → hand ray vs. shoulder → object
    public float ReachErrorM = -1f;    // reach: hand to the object
    public bool BeliefMatched = true;  // was the object where this roommate believed it was?
    public int FailedPickups, Replans;
}

/// Language commands for both controllers. The execution steps are shared, so the only difference
/// between the two roommates is where they believe things are:
///   state-driven: reads the world-state record, and re-plans if it changes mid-command;
///   scripted:     uses its own fixed plan (where it last put the cup) and never reads the record.
public abstract partial class RoommateBrain
{
    public const float CommandTimeout = 40f;
    public const float AimTolerance = 10f;     // degrees
    public const float ReachTolerance = 0.15f; // metres

    readonly Queue<ActionCommand> _queue = new Queue<ActionCommand>();
    ActionCommand _cmd;
    bool _hasCmd, _grabbed;
    int _phase, _attempts, _fp0, _rp0;
    float _phaseT, _cmdT0;
    Vector3 _goal, _dest;
    string _goalLoc, _destLoc;

    public bool HasCommand => _hasCmd || _queue.Count > 0;
    public bool CommandRunning => _hasCmd;
    public int QueuedCount => _queue.Count;
    /// The next waiting command; only valid while QueuedCount > 0.
    public ActionCommand NextQueued => _queue.Peek();
    public CommandOutcome LastOutcome { get; private set; }
    public int CommandsDone { get; private set; }
    public event System.Action<CommandOutcome> CommandFinished;

    // ------------------------------------------------------------------ what each controller believes
    /// Where this roommate believes an object or place is (cup: centre of the cup).
    protected abstract bool TryBelieve(string id, out Vector3 pos, out string location);
    /// State-driven re-reads its belief while acting; the script plans once.
    protected virtual bool RereadsBelief => false;
    /// The script keeps going after a failed pickup (it never checks); the state-driven roommate retries.
    protected virtual string BelievedCupStatus { get { var r = WS.Get(cup.id); return r != null ? r.status : cup.StatusString; } }
    /// Called when this roommate itself moved the cup during a command.
    protected virtual void OnCupMovedByCommand(string location, Vector3 position) { }

    /// Furniture and you: both controllers know where these are.
    protected bool TryLocateFixed(string id, out Vector3 pos, out string location)
    {
        if (id == RoommateKeywordParser.PlayerId && DemoController.I != null)
        {
            pos = DemoController.I.player.transform.position + Vector3.up * 1.5f; location = "you"; return true;
        }
        var a = Anchor.Get(id);
        if (a != null) { pos = a.PlacePos; location = id; return true; }
        pos = default; location = null; return false;
    }

    /// Ground truth, only used to score the result.
    bool TryActual(string id, out Vector3 pos, out string location)
    {
        if (id == cup.id) { pos = cup.Center; location = cup.ActualLocation; return true; }
        return TryLocateFixed(id, out pos, out location);
    }

    // ------------------------------------------------------------------ queue
    public void Enqueue(IEnumerable<ActionCommand> commands)
    {
        foreach (var c in commands)
        {
            if (c.Action == ActionType.Reset) { CancelCommands("ok, I stopped"); continue; }
            _queue.Enqueue(c);
        }
    }

    public void CancelCommands(string why)
    {
        _queue.Clear();
        if (_hasCmd) EndCommand(false, why);
        body.EndReach(); body.SetHandOverride(null); body.SetGaze(null);
    }

    /// New episode: forget queued commands without reporting them.
    protected void ClearCommands()
    {
        _queue.Clear(); _hasCmd = false;
        body.SetGaze(null);
    }

    /// Call every frame while HasCommand. Running until the queue is empty.
    protected BTStatus TickCommands()
    {
        if (!_hasCmd)
        {
            if (_queue.Count == 0) return BTStatus.Success;
            StartCommand(_queue.Dequeue());
            return BTStatus.Running;
        }
        if (Time.time - _cmdT0 > CommandTimeout) { EndCommand(false, "gave up: took too long"); return BTStatus.Running; }
        _phaseT += Time.deltaTime;
        StepCommand();
        return BTStatus.Running;
    }

    void Next() { _phase++; _phaseT = 0f; }

    void StartCommand(ActionCommand c)
    {
        _cmd = c; _hasCmd = true; _phase = 0; _phaseT = 0f; _cmdT0 = Time.time;
        _grabbed = false; _attempts = 0; _fp0 = FailedPickups; _rp0 = Replans;
        body.Stop(); body.EndReach(); body.SetHandOverride(null); body.SetGaze(null);
        WS.AddLog($"roommate: on it ({Describe(c)})");
        Speak("on it");

        switch (c.Action)
        {
            case ActionType.Clean:
                if (c.Target != cup.id) { EndCommand(false, $"I can only wash the cup"); return; }
                bool knowsWhere = BelievedCupLocation == cup.ActualLocation;
                if (BelievedCupStatus == "clean") { EndCommand(!cup.dirty, "your cup is already clean", beliefMatched: knowsWhere); return; }
                CleanupRequested = true;
                EndCommand(false, "ok, I'll clean up the cup", deferred: true, beliefMatched: knowsWhere);
                return;

            case ActionType.Put:
            case ActionType.Bring:
                if (c.Target != cup.id) { EndCommand(false, $"I can only carry the cup"); return; }
                if (!ResolveDestination(c)) { EndCommand(false, $"I don't know where {Pretty(c.Destination)} is"); return; }
                if (body.Held == cup) { _grabbed = true; _phase = 2; }
                else if (!Believe()) { EndCommand(false, "I don't know where the cup is"); return; }
                Say(c.Action == ActionType.Bring ? "bringing you your cup" : $"putting the cup {At(_destLoc, false)}");
                if (_phase == 0) body.MoveTo(_goal);
                else body.MoveTo(_dest);
                return;

            default:
                if (!Believe()) { EndCommand(false, $"I don't know where the {Pretty(c.Target)} is"); return; }
                Say(c.Action == ActionType.Find ? $"looking for your {Pretty(c.Target)}"
                  : c.Action == ActionType.Look ? $"looking at {The(c.Target)}"
                  : c.Action == ActionType.Point ? $"pointing at {The(c.Target)}"
                  : $"reaching for {The(c.Target)}");
                if (c.Action == ActionType.Reach) body.MoveTo(_goal);
                return;
        }
    }

    bool Believe() => TryBelieve(_cmd.Target, out _goal, out _goalLoc);

    /// State-driven: if the record changed since we started, aim at the new place (counts as a re-plan).
    void Refresh(bool walking)
    {
        if (!RereadsBelief) return;
        if (!TryBelieve(_cmd.Target, out var p, out var loc)) return;
        if ((p - _goal).sqrMagnitude < 0.04f) return;
        _goal = p; _goalLoc = loc; Replans++;
        WS.AddLog($"roommate: the {Pretty(_cmd.Target)} moved, so I re-planned (it is {At(loc, false)} now)");
        if (walking) body.MoveTo(_goal);
    }

    bool ResolveDestination(ActionCommand c)
    {
        string id = c.Destination;
        if (id == RoommateKeywordParser.PlayerId)
        {
            // bring: the surface closest to you (not the couch seat)
            var you = DemoController.I.player.transform.position;
            float best = float.MaxValue; Anchor pick = null;
            foreach (var a in Anchor.All)
            {
                if (a.id == "couch") continue;
                float d = Vector2.Distance(new Vector2(a.PlacePos.x, a.PlacePos.z), new Vector2(you.x, you.z));
                if (d < best) { best = d; pick = a; }
            }
            if (pick == null) return false;
            id = pick.id;
        }
        var anchor = Anchor.Get(id);
        if (anchor == null) return false;
        _dest = anchor.PlacePos; _destLoc = id;
        return true;
    }

    void StepCommand()
    {
        switch (_cmd.Action)
        {
            case ActionType.Look: StepLook(); break;
            case ActionType.Point:
            case ActionType.Find: StepPoint(); break;
            case ActionType.Reach: StepReach(); break;
            case ActionType.Put:
            case ActionType.Bring: StepCarry(); break;
            default: EndCommand(false, "I can't do that yet"); break;
        }
    }

    void StepLook()
    {
        Refresh(false);
        body.SetGaze(_goal);
        if (_phase == 0) { if (body.TurnTowards(_goal) || _phaseT > 2f) Next(); return; }
        if (_phaseT < 1.2f) return;
        TryActual(_cmd.Target, out var actual, out var actualLoc);
        float err = Vector3.Angle(_goal - body.EyePosition, actual - body.EyePosition);
        var o = Outcome(err < AimTolerance);
        o.AimErrorDeg = err; o.GazeErrorDeg = GazeError(actual); o.BeliefMatched = actualLoc == _goalLoc;
        Report(o, err < AimTolerance ? $"looked at {The(_cmd.Target)}" : $"looked at the wrong spot ({err:0}° off)",
               (IsPerson(_cmd.Target) ? "hi there" : $"that's the {Pretty(_cmd.Target)}"));
    }

    void StepPoint()
    {
        Refresh(false);
        body.SetGaze(_goal);
        if (_phase == 0) { if (body.TurnTowards(_goal) || _phaseT > 2f) Next(); return; }

        var s = body.shoulder.position;
        body.SetHandOverride(s + (_goal - s).normalized * body.armLength * 0.95f);
        if (_phaseT < 1.4f) return;

        TryActual(_cmd.Target, out var actual, out var actualLoc);
        float err = Vector3.Angle(body.hand.position - s, actual - s);   // where the arm really points (decides success, as before)
        bool matched = actualLoc == _goalLoc;
        bool ok = err < AimTolerance && (_cmd.Action != ActionType.Find || matched);
        var o = Outcome(ok);
        o.AimErrorDeg = Vector3.Angle(_goal - s, actual - s);           // where it meant to point
        o.PointErrorDeg = err; o.GazeErrorDeg = GazeError(actual); o.BeliefMatched = matched;
        string msg = _cmd.Action == ActionType.Find
            ? (ok ? $"your {Pretty(_cmd.Target)} is {At(_goalLoc)}" : $"I said {At(_goalLoc)}, but it is {At(actualLoc)}")
            : (ok ? $"pointed at {The(_cmd.Target)}" : $"pointed at the wrong spot ({err:0}° off)");
        // It says what it believes, right or wrong; the panel shows whether it was right.
        Report(o, msg, _cmd.Action == ActionType.Find ? $"your {Pretty(_cmd.Target)} is {At(_goalLoc)}" : (IsPerson(_cmd.Target) ? "you're right there" : $"the {Pretty(_cmd.Target)} is over there"));
    }

    void StepReach()
    {
        if (_phase == 0) { Refresh(true); if (body.Arrived) { body.StartReach(_goal); Next(); } return; }
        if (!body.ReachDone && _phaseT < 3f) return;
        TryActual(_cmd.Target, out var actual, out var actualLoc);
        float err = Vector3.Distance(body.hand.position, actual);
        var o = Outcome(err < ReachTolerance);
        o.ReachErrorM = err; o.BeliefMatched = actualLoc == _goalLoc;
        Report(o, err < ReachTolerance ? $"reached {The(_cmd.Target)}" : $"reached for an empty spot ({err:0.00} m off)",
               (IsPerson(_cmd.Target) ? "there you are" : $"there's the {Pretty(_cmd.Target)}"));
    }

    void StepCarry()
    {
        switch (_phase)
        {
            case 0: // walk to where it believes the cup is
                Refresh(true);
                if (body.Arrived) { body.StartReach(_goal); Next(); }
                return;

            case 1: // pick it up
                if (!body.ReachDone && _phaseT < 3f) return;
                body.EndReach();
                if (body.TryGrab(cup))
                {
                    _grabbed = true;
                    WS.Set(cup.id, "hand", cup.StatusString, "roommate", cup.transform.position);
                    OnCupMovedByCommand("hand", cup.transform.position);
                }
                else
                {
                    FailedPickups++;
                    WS.AddLog("roommate: pickup failed");
                    if (RereadsBelief && ++_attempts <= 2 && Believe())
                    {
                        _phase = 0; _phaseT = 0f; body.MoveTo(_goal); // look again where the record says
                        return;
                    }
                    else
                    {
                        var miss = Outcome(false); miss.BeliefMatched = false;
                        Report(miss, $"reached {At(_goalLoc)}, but the cup wasn't there", $"there's no cup {At(_goalLoc)}");
                        return;
                    }
                }
                body.MoveTo(_dest); Next();
                return;

            case 2: // carry it over
                if (body.Arrived) { body.StartReach(Up(_dest, 0.12f)); Next(); }
                return;

            case 3: // set it down
                if (!body.ReachDone && _phaseT < 3f) return;
                body.EndReach();
                bool holding = body.Held == cup;
                if (holding) body.Place(_dest);
                WS.Set(cup.id, _destLoc, holding ? cup.StatusString : BelievedCupStatus, "roommate", _dest);
                OnCupMovedByCommand(_destLoc, _dest);
                bool ok = _grabbed && cup.ActualLocation == _destLoc;
                var o = Outcome(ok);
                o.BeliefMatched = _grabbed;
                string did = _cmd.Action == ActionType.Bring ? $"brought your cup to the {Pretty(_destLoc)}" : $"put the cup {At(_destLoc)}";
                Report(o, ok ? did : $"thinks it {did}, but it never picked the cup up", $"done, I {did}");
                return;
        }
    }

    /// Where the head really faces vs. the object (issue #10). The rig limits the neck (±55° yaw, -10°..35° pitch)
    /// and smooths it with a 0.125 s time constant; this is read at the end of the 1.2 s / 1.4 s hold, so it has
    /// settled. -1 if the robot has no head.
    float GazeError(Vector3 actual)
    {
        if (body.head == null) return -1f;
        return Vector3.Angle(body.head.forward, actual - body.head.position);
    }

    CommandOutcome Outcome(bool success) => new CommandOutcome
    {
        Command = _cmd, Success = success, Seconds = Time.time - _cmdT0,
        FailedPickups = FailedPickups - _fp0, Replans = Replans - _rp0,
    };

    /// detail: what happened (HUD and eval CSV). speech: what the robot says, which is what it believes.
    void Report(CommandOutcome o, string detail, string speech = null)
    {
        o.Detail = detail;
        Publish(o, speech);
    }

    void EndCommand(bool success, string detail, bool deferred = false, bool beliefMatched = true)
    {
        var o = Outcome(success);
        o.Deferred = deferred; o.Detail = detail; o.BeliefMatched = beliefMatched;
        Publish(o);
    }

    void Publish(CommandOutcome o, string speech = null)
    {
        _hasCmd = false;
        body.EndReach(); body.SetHandOverride(null); body.SetGaze(null);
        LastOutcome = o; CommandsDone++;
        Say(o.Detail);
        Speak(speech ?? o.Detail);
        WS.AddLog($"roommate: {o.Detail}");
        CommandFinished?.Invoke(o);
    }

    static string Pretty(string id) => RoommateKeywordParser.Pretty(id);

    /// You, the person, are a valid target ("look at me").
    static bool IsPerson(string id) => id == RoommateKeywordParser.PlayerId;

    /// "the desk", or "you" for the person, so the robot never says "looked at the you".
    static string The(string id) => IsPerson(id) ? "you" : "the " + Pretty(id);

    /// "in the sink", "on the desk", "in my hand" (the robot speaking) or "in the robot's hand".
    static string At(string loc, bool robotSpeaking = true) => Plain.At(loc, robotSpeaking);

    /// A parsed command in words: "find your cup", "put the cup in the sink", "bring you the cup".
    public static string Describe(ActionCommand c)
    {
        string t = Pretty(c.Target);
        switch (c.Action)
        {
            case ActionType.Find: return $"find your {t}";
            case ActionType.Look: return $"look at {The(c.Target)}";
            case ActionType.Point: return $"point at {The(c.Target)}";
            case ActionType.Reach: return $"reach for {The(c.Target)}";
            case ActionType.Clean: return $"clean the {t}";
            case ActionType.Reset: return "stop";
            case ActionType.Bring:
                return c.Destination == RoommateKeywordParser.PlayerId || string.IsNullOrEmpty(c.Destination)
                    ? $"bring you the {t}" : $"bring the {t} to the {Pretty(c.Destination)}";
            case ActionType.Put: return $"put the {t} {Plain.At(c.Destination)}";
            default: return c.Action.ToString().ToLowerInvariant();
        }
    }
}
