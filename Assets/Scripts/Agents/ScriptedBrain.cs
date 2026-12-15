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

    public override void BeginEpisode()
    {
        base.BeginEpisode();
        var cup0 = cup.transform.position;
        var table = Anchor.Get("table").PlacePos;
        var sink = Anchor.Get("sink").PlacePos;
        var couch = Anchor.Get("couch").PlacePos;
        _plan.Clear();
        _plan.Add(new Step(Op.Walk, cup0, null, "walk to cup (scripted pos)"));
        _plan.Add(new Step(Op.Grab, cup0, null, "pick up cup"));
        _plan.Add(new Step(Op.Walk, table, null, "walk to table"));
        _plan.Add(new Step(Op.Drink, default, null, "drinking coffee"));
        _plan.Add(new Step(Op.Place, table, "table", "put cup on table"));
        _plan.Add(new Step(Op.Walk, couch, null, "relaxing by the couch"));
        _plan.Add(new Step(Op.WaitForTrigger, default, null, "waiting (asked | you're away)"));
        _plan.Add(new Step(Op.Walk, table, null, "walk to table (scripted pos)"));
        _plan.Add(new Step(Op.Grab, table, null, "pick up cup"));
        _plan.Add(new Step(Op.Walk, sink, null, "walk to sink"));
        _plan.Add(new Step(Op.Place, sink, "sink", "put cup on sink"));
        _plan.Add(new Step(Op.Wash, default, null, "washing the cup"));
        _plan.Add(new Step(Op.Done, default, null, "cleanup done"));
        _i = 0; _started = false; _beliefStatus = "clean";
    }

    void Update()
    {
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
                if (!body.TryGrab(cup)) { FailedPickups++; WS.AddLog("roommate: pickup failed (cup not where the script expected)"); }
                WS.Set(cup.id, "hand", _beliefStatus, "roommate", body.hand.position); // scripted effect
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
