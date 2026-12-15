using UnityEngine;

/// PROPOSED: a behavior tree that reads the world state before every action and re-plans when it changes.
public class StateDrivenBrain : RoommateBrain
{
    public override string AgentName => "State-driven roommate (behavior tree)";
    public int maxCleanupAttempts = 4;

    BTNode _root;
    bool _thirsty;
    int _attempts;
    float _timer;

    ObjectRecord CupRec => WS.Get(cup.id);
    bool Holding => cup.HeldBy == body;

    void Awake() { _root = Build(); }

    public override void BeginEpisode()
    {
        base.BeginEpisode();
        _thirsty = true; _attempts = 0;
        _root.Reset();
    }

    void Update()
    {
        if (Finished && !HasCommand) return;
        _root.Tick();
    }

    // ---------------------------------------------------------------- beliefs (for typed commands)
    protected override bool RereadsBelief => true;

    protected override bool TryBelieve(string id, out Vector3 pos, out string location)
    {
        if (id == cup.id)
        {
            var r = CupRec;
            if (r == null) { pos = default; location = null; return false; }
            pos = r.location == "hand" ? r.position : Up(r.position); location = r.location;
            return true;
        }
        return TryLocateFixed(id, out pos, out location);
    }

    // ---------------------------------------------------------------- tree
    BTNode Build()
    {
        return new BTSelector("Root",
            new BTSequence("Do what you asked",
                new BTCondition("you asked for something", () => HasCommand),
                new BTAction("follow your request", null, TickCommands)),

            new BTSequence("Clean up the cup",
                new BTCondition("cup dirty & (asked | you're away)",
                    () => DrinkDone && CupRec != null && CupRec.status == "dirty" && CleanupTriggered),
                new BTCondition("not given up", () =>
                {
                    _attempts++;
                    if (_attempts > maxCleanupAttempts) { Finish("gave up: could not find the cup"); return false; }
                    return true;
                }),
                GoToCup(),
                GrabCup(),
                GoToAnchor("sink"),
                PlaceOn("sink"),
                Wash(),
                Do("done", () => { CleanupRequested = false; Finish("cleanup done"); })),

            new BTSequence("Have a drink",
                new BTCondition("thirsty & cup clean & free",
                    () => _thirsty && CupRec != null && CupRec.status == "clean" && cup.HeldBy == null),
                GoToCup(),
                GrabCup(),
                GoToAnchor("table"),
                Drink(),
                PlaceOn("table"),
                Do("leaving the cup on the table", () => { _thirsty = false; DrinkDone = true; })),

            Idle());
    }

    BTNode Do(string name, System.Action a) => new BTAction(name, () => { Say(name); a(); }, () => BTStatus.Success);

    /// Walks to where the WORLD STATE says the cup is; if the record changes en route, re-plans.
    BTNode GoToCup()
    {
        Vector3 target = Vector3.zero;
        return new BTAction("walk to cup",
            () =>
            {
                target = CupRec.position;
                Say($"walking to the cup {Plain.At(CupRec.location)}");
                body.MoveTo(target);
            },
            () =>
            {
                if (Holding) return BTStatus.Success;
                var r = CupRec;
                if ((r.position - target).sqrMagnitude > 0.04f)
                {
                    target = r.position;
                    Replans++;
                    WS.AddLog($"roommate: the cup moved, so I re-planned (it is {Plain.At(r.location)} now)");
                    Say($"re-planning: the cup is {Plain.At(r.location)} now");
                    body.MoveTo(target);
                }
                return body.Arrived ? BTStatus.Success : BTStatus.Running;
            });
    }

    BTNode GrabCup()
    {
        Vector3 target = Vector3.zero;
        return new BTAction("pick up cup",
            () => { target = CupRec.position; Say("picking up the cup"); body.StartReach(Up(target)); },
            () =>
            {
                if (Holding) { body.EndReach(); return BTStatus.Success; }
                if ((CupRec.position - target).sqrMagnitude > 0.04f) { body.EndReach(); return BTStatus.Failure; } // moved: re-plan
                if (!body.ReachDone) return BTStatus.Running;
                body.EndReach();
                if (body.TryGrab(cup))
                {
                    WS.Set(cup.id, "hand", cup.StatusString, "roommate", cup.transform.position);
                    return BTStatus.Success;
                }
                FailedPickups++;
                WS.AddLog("roommate: pickup failed");
                return BTStatus.Failure;
            });
    }

    BTNode GoToAnchor(string id)
    {
        return new BTAction($"walk to {id}",
            () => { Say($"walking to the {Plain.Name(id)}"); body.MoveTo(Anchor.Get(id).PlacePos); },
            () => body.Arrived ? BTStatus.Success : BTStatus.Running);
    }

    BTNode PlaceOn(string id)
    {
        Vector3 p = Vector3.zero;
        return new BTAction($"put cup on {id}",
            () => { p = Anchor.Get(id).PlacePos; Say($"putting the cup {Plain.At(id)}"); body.StartReach(Up(p, 0.12f)); },
            () =>
            {
                if (!Holding) { body.EndReach(); return BTStatus.Failure; }
                if (!body.ReachDone) return BTStatus.Running;
                body.Place(p);
                body.EndReach();
                WS.Set(cup.id, id, cup.StatusString, "roommate", p);
                return BTStatus.Success;
            });
    }

    BTNode Drink()
    {
        return new BTAction("drink",
            () => { _timer = 0f; Say("drinking coffee"); },
            () =>
            {
                if (!Holding) return BTStatus.Failure;
                _timer += Time.deltaTime;
                body.SetHandOverride(body.shoulder.position + Vector3.up * 0.32f + body.transform.forward * 0.12f - body.transform.right * 0.2f);
                if (_timer < 2.0f) return BTStatus.Running;
                body.SetHandOverride(null);
                cup.SetDirty(true);
                WS.Set(cup.id, "hand", "dirty", "roommate", cup.transform.position);
                return BTStatus.Success;
            });
    }

    BTNode Wash()
    {
        return new BTAction("wash cup",
            () => { _timer = 0f; Say("washing the cup"); },
            () =>
            {
                if (cup.ActualLocation != "sink") return BTStatus.Failure;
                _timer += Time.deltaTime;
                var c = cup.Center + new Vector3(Mathf.Sin(_timer * 14f) * 0.08f, 0.05f, 0f);
                body.SetHandOverride(c);
                if (_timer < 1.6f) return BTStatus.Running;
                body.SetHandOverride(null);
                cup.SetDirty(false);
                WS.Set(cup.id, "sink", "clean", "roommate", cup.transform.position);
                return BTStatus.Success;
            });
    }

    /// Wander to the couch; abort as soon as there is cleanup to do.
    BTNode Idle()
    {
        return new BTAction("relax on couch",
            () => { Say("relaxing by the couch"); body.MoveTo(Anchor.Get("couch").PlacePos); },
            () =>
            {
                bool work = DrinkDone && CupRec != null && CupRec.status == "dirty" && CleanupTriggered;
                bool drink = _thirsty && CupRec != null && CupRec.status == "clean" && cup.HeldBy == null;
                return work || drink || HasCommand ? BTStatus.Failure : BTStatus.Running;
            });
    }
}
