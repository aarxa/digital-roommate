using Unity.AI.Navigation;
using UnityEngine;

/// Owns the episode: layout, which roommate is active, you stepping out / coming home, perturbations.
public class DemoController : MonoBehaviour
{
    public static DemoController I;

    [Header("Scene refs")]
    public NavMeshSurface surface;
    public RoommateBody body;
    public StateDrivenBrain stateDriven;
    public ScriptedBrain scripted;
    public Cup cup;
    public Transform table;
    public Transform roommateStart;
    public PlayerController player;
    public Transform playerHome, hallway;
    public Camera playerCam, observerCam;

    [Header("Layout randomization")]
    public Vector2 tableMin = new Vector2(0.6f, -2.4f);
    public Vector2 tableMax = new Vector2(4.2f, 1.4f);
    public Bounds apartment = new Bounds(new Vector3(0f, 1.25f, 0f), new Vector3(12f, 4f, 8f));

    [Header("Mode")]
    public bool useBaseline;
    public bool autonomousCleanup = true;

    public bool EvalRunning { get; set; }
    public bool ObserverOverride { get; set; }
    public int LayoutSeed { get; private set; }
    public RoommateBrain Active => useBaseline ? (RoommateBrain)scripted : stateDriven;

    Vector3 _defaultTable;
    Vector3 _counterHome;

    void Awake()
    {
        I = this;
        _defaultTable = table.position;
    }

    void Start()
    {
        surface.BuildNavMesh();
        body.agent.enabled = true;
        _counterHome = Anchor.Get("counter").place.position;
        ResetEpisode();

        // Headless check: Player -batchmode -autoeval N  → runs N layouts, writes CSV, quits.
        var args = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(args, "-autoeval");
        if (i >= 0)
        {
            int n = i + 1 < args.Length && int.TryParse(args[i + 1], out var v) ? v : 10;
            var ev = GetComponent<EvalRunner>();
            ev.quitWhenDone = true;
            ev.Run(n);
        }

        // Headless language eval: Player -batchmode -autoeval-commands N → typed commands on N layouts.
        // Add -parser llm for the cloud LLM parser (needs ANTHROPIC_API_KEY or anthropic_api_key.txt), or
        // -parser local [-ollama-model NAME] for a model running on this machine through Ollama, and
        // -commands paraphrase to type the paraphrased commands instead of the canonical ones (issue #4).
        int j = System.Array.IndexOf(args, "-autoeval-commands");
        if (j >= 0)
        {
            int n = j + 1 < args.Length && int.TryParse(args[j + 1], out var v) ? v : 16;
            var ce = GetComponent<CommandEvalRunner>();
            int s = System.Array.IndexOf(args, "-commands");
            ce.useParaphrases = s >= 0 && s + 1 < args.Length && args[s + 1].ToLowerInvariant().StartsWith("para");
            ce.quitWhenDone = true;
            ce.Run(n);
        }

        // Headless parse test: Player -batchmode -autoeval-parse [-parser llm] → the parse test set only, CSV, quit.
        if (System.Array.IndexOf(args, "-autoeval-parse") >= 0)
        {
            var ce = GetComponent<CommandEvalRunner>();
            ce.quitWhenDone = true;
            ce.RunParseOnly();
        }
    }

    void Update()
    {
        bool home = apartment.Contains(player.transform.position);
        if (home != WorldState.I.PlayerHome) WorldState.I.SetPlayerHome(home);

        // When you are away the presenter/observer view takes over (Tab flips it).
        bool observer = ObserverOverride ^ !WorldState.I.PlayerHome;
        playerCam.enabled = !observer;
        observerCam.enabled = observer;

        Active.AutonomousCleanup = autonomousCleanup;
        if (!EvalRunning) HandleKeys();
    }

    void HandleKeys()
    {
        if (In.Down(KeyCode.O)) ToggleOut();
        if (In.Down(KeyCode.C)) AskCleanup();
        if (In.Down(KeyCode.P)) PerturbCup(null);
        if (In.Down(KeyCode.R)) ResetEpisode();
        if (In.Down(KeyCode.L)) RandomizeLayout(Random.Range(0, 100000));
        if (In.Down(KeyCode.B)) { useBaseline = !useBaseline; ResetEpisode(); }
        if (In.Down(KeyCode.M)) autonomousCleanup = !autonomousCleanup;
        if (In.Down(KeyCode.Tab)) ObserverOverride = !ObserverOverride;
    }

    // ------------------------------------------------------------------ episode
    public void ResetEpisode() => ResetEpisode(null);

    public void ResetEpisode(System.Random rng)
    {
        stateDriven.enabled = false;
        scripted.enabled = false;
        body.DropAll();
        body.Stop();

        var counter = Anchor.Get("counter");
        float jitter = rng != null ? (float)(rng.NextDouble() * 1.2 - 0.7) : 0f;
        counter.place.position = _counterHome + Vector3.right * jitter;
        cup.SetDirty(false);
        cup.PlaceAt(counter.PlacePos);

        var start = roommateStart.position;
        if (rng != null) start += new Vector3((float)(rng.NextDouble() * 2 - 1), 0f, (float)(rng.NextDouble() * 2 - 1));
        body.Warp(start);

        var ws = WorldState.I;
        ws.Clear();
        ws.Set(cup.id, "counter", "clean", "init", cup.transform.position);
        ws.Set("table", $"({table.position.x:0.0}, {table.position.z:0.0})", "in place", "init", table.position);
        ws.AddLog($"new run with the {(useBaseline ? "scripted baseline" : "state-driven roommate")}");

        Active.enabled = true;
        Active.AutonomousCleanup = autonomousCleanup;
        Active.BeginEpisode();
    }

    public void RandomizeLayout(int seed)
    {
        LayoutSeed = seed;
        var rng = new System.Random(seed);
        table.position = new Vector3(
            Mathf.Lerp(tableMin.x, tableMax.x, (float)rng.NextDouble()), 0f,
            Mathf.Lerp(tableMin.y, tableMax.y, (float)rng.NextDouble()));
        table.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
        ResetEpisode(rng);
    }

    public void DefaultLayout()
    {
        LayoutSeed = 0;
        table.position = _defaultTable; table.rotation = Quaternion.identity;
        ResetEpisode();
    }

    // ------------------------------------------------------------------ you
    public void StepOut() { player.Teleport(hallway.position, hallway.eulerAngles.y); WorldState.I.SetPlayerHome(false); }
    public void ComeHome() { player.Teleport(playerHome.position, playerHome.eulerAngles.y); WorldState.I.SetPlayerHome(true); }
    public void ToggleOut() { if (WorldState.I.PlayerHome) StepOut(); else ComeHome(); }

    public void AskCleanup()
    {
        Active.CleanupRequested = true;
        WorldState.I.AddLog("you: \"Hey, could you clean up your cup?\"");
    }

    /// Someone else moves the cup to a different surface (the "cup moved while you are away" case).
    public bool PerturbCup(System.Random rng)
    {
        if (cup.HeldBy != null) { WorldState.I.AddLog("can't move the cup: the roommate is holding it"); return false; }
        string[] options = { "desk", "coffee_table", "counter", "table" };
        string current = cup.ActualLocation;
        string pick;
        do
        {
            pick = options[rng != null ? rng.Next(options.Length) : Random.Range(0, options.Length)];
        } while (pick == current);

        var a = Anchor.Get(pick);
        var offset = new Vector3(rng != null ? (float)(rng.NextDouble() * 0.3 - 0.15) : Random.Range(-0.15f, 0.15f), 0f, 0f);
        cup.PlaceAt(a.PlacePos + offset);
        WorldState.I.Set(cup.id, pick, cup.StatusString, "someone else", cup.transform.position);
        return true;
    }

    // ------------------------------------------------------------------ metrics
    public bool SceneSuccess => Active.Finished && cup.ActualLocation == "sink" && !cup.dirty;

    /// Does the active roommate's own belief about the cup (where it is, and whether it is dirty) match the scene?
    /// The state-driven roommate believes the world-state record; the scripted baseline believes its own steps.
    public bool StateMatches =>
        Active.BelievedCupLocation == cup.ActualLocation && Active.BelievedCupState == cup.StatusString;
}
