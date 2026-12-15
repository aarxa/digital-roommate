using System.Collections.Generic;
using UnityEngine;

/// BASELINE: plays a fixed series of actions planned once at the start of the episode and
/// ignores the world state. It still logs the *expected* effect of each scripted action.
public class ScriptedBrain : RoommateBrain
{
    public override string AgentName => "Scripted baseline (fixed sequence)";

    enum Op { Walk, Grab, Drink, Place, WaitForTrigger, Wash, Done }

    struct Step
    {
        public Op op; public Vector3 pos; public string loc; public string label;
        public Step(Op o, Vector3 p, string l, string lab) { op = o; pos = p; loc = l; label = lab; }
    }

    readonly List<Step> _plan = new List<Step>();
    int _i; bool _started; float _timer;
    string _beliefStatus;
    Vector3 _beliefPos; string _beliefLoc;   // where the script thinks the cup is (only its own actions)

    // ---------------------------------------------------------------- beliefs (for typed commands)
    protected override string BelievedCupStatus => _beliefStatus;
    public override string BelievedCupLocation => _beliefLoc;

    protected override bool TryBelieve(string id, out Vector3 pos, out string location)
    {
        if (id == cup.id)
        {
            pos = _beliefLoc == "hand" ? body.hand.position : Up(_beliefPos); location = _beliefLoc;
            return true;
        }
        return TryLocateFixed(id, out pos, out location);
    }

    protected override void OnCupMovedByCommand(string location, Vector3 position)
    {
        _beliefLoc = location;
        if (location != "hand") _beliefPos = position;
    }

    /// Commands wait until the script is idle: relaxing, waiting to be asked, or done.
    bool Interruptible => Finished || _i >= _plan.Count || _plan[_i].op == Op.WaitForTrigger ||
                          (_plan[_i].op == Op.Walk && _plan[_i].label.StartsWith("relaxing"));

    public override void BeginEpisode()
    {
        base.BeginEpisode();
        var cup0 = cup.transform.position;
        var table = Anchor.Get("table").PlacePos;
        var sink = Anchor.Get("sink").PlacePos;
        var couch = Anchor.Get("couch").PlacePos;
        _plan.Clear();
        _plan.Add(new Step(Op.Walk, cup0, null, "walking to where the script expects the cup"));
        _plan.Add(new Step(Op.Grab, cup0, null, "picking up the cup"));
        _plan.Add(new Step(Op.Walk, table, null, "walking to the table"));
        _plan.Add(new Step(Op.Drink, default, null, "drinking coffee"));
        _plan.Add(new Step(Op.Place, table, "table", "putting the cup on the table"));
        _plan.Add(new Step(Op.Walk, couch, null, "relaxing by the couch"));
        _plan.Add(new Step(Op.WaitForTrigger, default, null, "waiting to be asked (or for you to step out)"));
        _plan.Add(new Step(Op.Walk, table, null, "walking to the table (where the script expects the cup)"));
        _plan.Add(new Step(Op.Grab, table, null, "picking up the cup"));
        _plan.Add(new Step(Op.Walk, sink, null, "walking to the sink"));
        _plan.Add(new Step(Op.Place, sink, "sink", "putting the cup in the sink"));
        _plan.Add(new Step(Op.Wash, default, null, "washing the cup"));
        _plan.Add(new Step(Op.Done, default, null, "cleanup done"));
        _i = 0; _started = false; _beliefStatus = "clean";
        _beliefPos = cup0; _beliefLoc = cup.ActualLocation;
    }

    void Update()
    {
        if (HasCommand && (CommandRunning || Interruptible))
        {
            TickCommands();
            if (!HasCommand) _started = false; // re-enter the step it was on
            return;
        }
        if (Finished || _i >= _plan.Count) return;
        var s = _plan[_i];
        if (!_started) { _started = true; _timer = 0f; Say(s.label); Enter(s); }
        if (Tick(s)) { _i++; _started = false; }
    }

    void Enter(Step s)
    {
        switch (s.op)
        {
            case Op.Walk: body.MoveTo(s.pos); break;
            case Op.Grab: body.StartReach(Up(s.pos)); break;
            case Op.Place: body.StartReach(Up(s.pos, 0.12f)); break;
        }
    }

    bool Tick(Step s)
    {
        bool holding = cup.HeldBy == body;
        switch (s.op)
        {
            case Op.Walk: return body.Arrived;

            case Op.Grab:
                if (!body.ReachDone) return false;
                body.EndReach();
                if (!body.TryGrab(cup))
                {
                    // The gripper closed on nothing. The script has no step for that, so it stops here instead of
                    // pretending to carry, drink from or wash a cup it never picked up.
                    FailedPickups++;
                    WS.AddLog("roommate: pickup failed, no cup where the script expected it");
                    Fail($"no cup {Plain.At(s.loc ?? _beliefLoc)}, so my script stopped");
                    return true;
                }
                WS.Set(cup.id, "hand", _beliefStatus, "roommate", body.hand.position); // scripted effect
                _beliefLoc = "hand";
                return true;

            case Op.Drink:
                _timer += Time.deltaTime;
                body.SetHandOverride(body.shoulder.position + Vector3.up * 0.32f + body.transform.forward * 0.12f - body.transform.right * 0.2f);
                if (_timer < 2.0f) return false;
                body.SetHandOverride(null);
                if (holding) cup.SetDirty(true);
                _beliefStatus = "dirty";
                WS.Set(cup.id, "hand", _beliefStatus, "roommate", body.hand.position);
                return true;

            case Op.Place:
                if (!body.ReachDone) return false;
                body.EndReach();
                body.Place(s.pos);
                WS.Set(cup.id, s.loc, _beliefStatus, "roommate", s.pos);
                _beliefPos = s.pos; _beliefLoc = s.loc;
                if (s.loc == "table") DrinkDone = true;
                return true;

            case Op.WaitForTrigger:
                return CleanupTriggered;

            case Op.Wash:
                _timer += Time.deltaTime;
                body.SetHandOverride(Anchor.Get("sink").PlacePos + new Vector3(Mathf.Sin(_timer * 14f) * 0.08f, 0.1f, 0f));
                if (_timer < 1.6f) return false;
                body.SetHandOverride(null);
                if (cup.ActualLocation == "sink") cup.SetDirty(false);
                _beliefStatus = "clean";
                WS.Set(cup.id, "sink", "clean", "roommate", Anchor.Get("sink").PlacePos);
                return true;

            case Op.Done:
                CleanupRequested = false;
                Finish("cleanup done (script finished)");
                return true;
        }
        return true;
    }
}
