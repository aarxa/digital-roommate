using UnityEngine;
using UnityEngine.AI;

/// Embodiment shared by both roommates: NavMesh walking, a one-arm reach, and attach-point pickups.
[RequireComponent(typeof(NavMeshAgent))]
public class RoommateBody : MonoBehaviour
{
    public NavMeshAgent agent;
    public Transform shoulder, hand, arm;
    [Header("Two-bone arm (optional: replaces the stretch cylinder)")]
    public Transform upperArm, foreArmSleeve, foreArmRod, elbow;
    public float upperLen = 0.48f, foreLen = 0.48f;
    public float armLength = 1.45f;
    public float grabRange = 1.4f;   // max horizontal distance body→cup for a pickup
    public float handSpeed = 2.2f;

    public Cup Held { get; private set; }
    public int Collisions { get; set; }

    Vector3 _handLocal;
    Vector3? _reachTarget;     // world
    Vector3? _handOverride;    // world, e.g. drinking / washing / pointing
    Vector3? _gaze;            // world: what a language command told it to look at
    int _moveFrame;
    Vector3 _faceTarget; bool _hasFace;

    void Awake()
    {
        if (!agent) agent = GetComponent<NavMeshAgent>();
        _handLocal = RestLocal();
    }

    Vector3 RestLocal()
    {
        var s = transform.InverseTransformPoint(shoulder.position);
        return s + new Vector3(0f, -0.55f, 0.18f) + (Held ? new Vector3(-0.1f, 0.25f, 0.2f) : Vector3.zero);
    }

    // ---------------- locomotion ----------------
    public void MoveTo(Vector3 worldTarget)
    {
        if (!agent.enabled || !agent.isOnNavMesh) return;
        var p = worldTarget; p.y = 0f;
        if (NavMesh.SamplePosition(p, out var hit, 2.5f, NavMesh.AllAreas)) p = hit.position;
        agent.isStopped = false;
        agent.SetDestination(p);
        _moveFrame = Time.frameCount;
        _faceTarget = worldTarget; _hasFace = true;
    }

    public bool Arrived
    {
        get
        {
            if (!agent.enabled || !agent.isOnNavMesh) return false;
            if (Time.frameCount <= _moveFrame + 1 || agent.pathPending) return false;
            return agent.remainingDistance <= agent.stoppingDistance + 0.1f;
        }
    }

    public void Stop() { if (agent.enabled && agent.isOnNavMesh) agent.ResetPath(); _hasFace = false; }

    public void Warp(Vector3 p)
    {
        if (NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) p = hit.position;
        if (agent.enabled) agent.Warp(p); else transform.position = p;
        _hasFace = false;
    }

    // ---------------- arm ----------------
    public void StartReach(Vector3 worldTarget) { _reachTarget = worldTarget; _handOverride = null; }
    public void EndReach() { _reachTarget = null; }
    public void SetHandOverride(Vector3? world) { _handOverride = world; }
    public void SetGaze(Vector3? world) { _gaze = world; }

    /// Rotates in place toward a world point; true once it is facing it.
    public bool TurnTowards(Vector3 world, float degPerSec = 240f)
    {
        var d = world - transform.position; d.y = 0f;
        if (d.sqrMagnitude < 1e-4f) return true;
        var q = Quaternion.LookRotation(d);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, q, degPerSec * Time.deltaTime);
        return Quaternion.Angle(transform.rotation, q) < 3f;
    }

    /// Where the robot's head is (the rig sets it; a sensible height otherwise).
    [HideInInspector] public Transform head;
    public Vector3 EyePosition => head != null ? head.position : transform.position + Vector3.up * 1.45f;

    Vector3 Clamp(Vector3 world)
    {
        var d = world - shoulder.position;
        return shoulder.position + Vector3.ClampMagnitude(d, armLength);
    }

    /// Where the robot's eyes should look: reach target, else where it is walking, else ahead.
    public Vector3 LookPoint =>
        _gaze ?? _reachTarget ?? _handOverride ?? (agent.enabled && agent.isOnNavMesh && agent.hasPath ? agent.steeringTarget + Vector3.up * 0.9f
                                          : transform.position + transform.forward * 2f + Vector3.up * 1.4f);
    public bool Reaching => _reachTarget.HasValue;

    public bool ReachDone =>
        _reachTarget.HasValue && Vector3.Distance(hand.position, Clamp(_reachTarget.Value)) < 0.04f;

    public bool TryGrab(Cup cup)
    {
        if (cup == null || cup.HeldBy != null || Held != null) return false;
        var a = new Vector2(transform.position.x, transform.position.z);
        var b = new Vector2(cup.transform.position.x, cup.transform.position.z);
        if (Vector2.Distance(a, b) > grabRange) return false;
        if (Vector3.Distance(hand.position, cup.Center) > 0.35f) return false;
        cup.AttachTo(this);
        Held = cup;
        return true;
    }

    public bool Place(Vector3 surfacePoint)
    {
        if (Held == null) return false;
        Held.PlaceAt(surfacePoint);
        Held = null;
        return true;
    }

    public void DropAll()
    {
        if (Held != null) { Held.PlaceAt(new Vector3(transform.position.x, 0f, transform.position.z)); Held = null; }
        _reachTarget = null; _handOverride = null; _gaze = null;
    }

    void Update()
    {
        // turn to face the thing we walked to once we arrive
        if (_hasFace && agent.enabled && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance < 0.3f)
        {
            var d = _faceTarget - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.0004f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 360f * Time.deltaTime);
        }
    }

    void LateUpdate()
    {
        Vector3 desiredLocal =
            _reachTarget.HasValue ? transform.InverseTransformPoint(Clamp(_reachTarget.Value)) :
            _handOverride.HasValue ? transform.InverseTransformPoint(Clamp(_handOverride.Value)) :
            RestLocal();
        _handLocal = Vector3.MoveTowards(_handLocal, desiredLocal, handSpeed * Time.deltaTime);
        hand.position = transform.TransformPoint(_handLocal);

        if (upperArm != null)
        {
            // analytic two-bone IK with a telescoping forearm (so long reaches still connect)
            var hint = transform.right * 0.7f - transform.forward * 0.45f - transform.up * 0.35f;
            SolveArm(shoulder.position, hand.position, hint, upperLen, foreLen, upperArm, foreArmSleeve, foreArmRod, elbow);
        }
        else
        {
            // stretch the arm cylinder from shoulder to hand (fallback)
            var s = shoulder.position; var h = hand.position; var v = h - s;
            arm.position = (s + h) * 0.5f;
            if (v.sqrMagnitude > 1e-6f) arm.rotation = Quaternion.FromToRotation(Vector3.up, v.normalized);
            arm.localScale = new Vector3(0.08f, v.magnitude * 0.5f, 0.08f);
        }

        if (Held != null && WorldState.I != null) WorldState.I.Track(Held.id, Held.transform.position);
    }

    /// Places upper-arm / forearm cylinders between shoulder s and hand h, bending at the elbow toward hint.
    public static void SolveArm(Vector3 s, Vector3 h, Vector3 hint, float l1, float l2,
                                Transform upper, Transform sleeve, Transform rod, Transform elbowJoint)
    {
        var v = h - s; float d = Mathf.Max(v.magnitude, 1e-4f); var dir = v / d;
        float L2 = Mathf.Max(l2, d - l1 * 0.92f);          // telescope when the target is far
        float dc = Mathf.Clamp(d, Mathf.Abs(l1 - L2) + 1e-3f, l1 + L2 - 1e-3f);
        float a = (l1 * l1 - L2 * L2 + dc * dc) / (2f * dc);
        float r = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        var perp = hint - dir * Vector3.Dot(hint, dir);
        perp = perp.sqrMagnitude < 1e-6f ? Vector3.Cross(dir, Vector3.up).normalized : perp.normalized;
        var e = s + dir * a + perp * r;
        Segment(upper, s, e);
        var fd = (h - e).normalized;
        if (sleeve) Segment(sleeve, e, e + fd * Mathf.Min(l2, (h - e).magnitude));
        if (rod) Segment(rod, e, h);
        if (elbowJoint) elbowJoint.position = e;
    }

    static void Segment(Transform t, Vector3 a, Vector3 b)
    {
        var v = b - a;
        t.position = (a + b) * 0.5f;
        if (v.sqrMagnitude > 1e-8f) t.rotation = Quaternion.FromToRotation(Vector3.up, v.normalized);
        var ls = t.localScale; t.localScale = new Vector3(ls.x, v.magnitude * 0.5f, ls.z);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<Prop>() != null) Collisions++;
    }
}
