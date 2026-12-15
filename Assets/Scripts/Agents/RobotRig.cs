using UnityEngine;

/// Cosmetic animation for the roommate robot: head and eyes track what it is doing, the legs walk with
/// the NavMesh agent, the status ring shows its state (cyan idle · amber carrying · green washing · red failed).
public class RobotRig : MonoBehaviour
{
    public RoommateBody body;
    public Transform head, eyeL, eyeR;
    [Header("Legs (two-bone IK per leg, driven by how far the body moved)")]
    public Transform hipL, hipR, kneeL, kneeR, ankleL, ankleR;
    public float thighLen = 0.4f, shinLen = 0.4f, hipHeight = 0.84f, ankleHeight = 0.08f;
    public float maxStride = 0.22f, stepLift = 0.09f, fullStrideSpeed = 1.2f;
    public Transform leftShoulder, leftUpper, leftSleeve, leftRod, leftElbow, leftHand;
    public Transform fingerA, fingerB;
    public Renderer[] statusLights;
    public Material idleMat, carryMat, washMat, failMat, doneMat;

    Vector3 _eyeHomeL, _eyeHomeR, _eyeScale;
    int _lastFails; float _failUntil, _blinkAt, _grip;
    float _phase, _amp; Vector3 _lastPos; float _lastYaw;

    void Start()
    {
        _eyeHomeL = eyeL.localPosition; _eyeHomeR = eyeR.localPosition; _eyeScale = eyeL.localScale;
        body.head = head;
        _blinkAt = Time.time + 2f;
        _lastPos = transform.position; _lastYaw = transform.eulerAngles.y;
    }

    void LateUpdate()
    {
        var brain = DemoController.I != null ? DemoController.I.Active : null;

        // ----- head turns toward what it's doing (limited like a neck)
        var look = body.LookPoint;
        var local = transform.InverseTransformPoint(look) - transform.InverseTransformPoint(head.position);
        float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55f, 55f);
        float pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -10f, 35f);
        head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(pitch, yaw, 0f), 1f - Mathf.Exp(-8f * Time.deltaTime));

        // ----- eyes drift on the face screen and blink
        var off = new Vector3(Mathf.Clamp(yaw / 55f, -1f, 1f) * 0.018f, Mathf.Clamp(-pitch / 35f, -1f, 1f) * 0.012f, 0f);
        eyeL.localPosition = _eyeHomeL + off; eyeR.localPosition = _eyeHomeR + off;
        float blink = 1f;
        if (Time.time > _blinkAt) { float t = Time.time - _blinkAt; blink = Mathf.Clamp01(Mathf.Abs(t - 0.07f) / 0.07f); if (t > 0.14f) _blinkAt = Time.time + Random.Range(2.5f, 5f); }
        eyeL.localScale = eyeR.localScale = new Vector3(_eyeScale.x, _eyeScale.y * Mathf.Max(0.1f, blink), _eyeScale.z);

        // ----- legs walk with the body
        Walk();

        // ----- gripper closes when holding something
        _grip = Mathf.MoveTowards(_grip, body.Held != null ? 1f : 0f, 4f * Time.deltaTime);
        float gap = Mathf.Lerp(0.055f, 0.04f, _grip);
        fingerA.localPosition = new Vector3(-gap, fingerA.localPosition.y, fingerA.localPosition.z);
        fingerB.localPosition = new Vector3(gap, fingerB.localPosition.y, fingerB.localPosition.z);

        // ----- idle left arm: same two-bone solver, hand resting by the hip
        float armSwing = -0.09f * _amp * Mathf.Cos(_phase * 2f * Mathf.PI); // opposite to the left leg
        leftHand.position = leftShoulder.position + transform.TransformVector(new Vector3(-0.04f, -0.55f, 0.16f + armSwing + Mathf.Sin(Time.time * 1.3f) * 0.015f));
        RoommateBody.SolveArm(leftShoulder.position, leftHand.position, -transform.right * 0.7f - transform.forward * 0.45f - transform.up * 0.35f,
                              body.upperLen, body.foreLen, leftUpper, leftSleeve, leftRod, leftElbow);

        // ----- status ring
        if (brain != null && brain.FailedPickups > _lastFails) _failUntil = Time.time + 1.6f;
        if (brain != null) _lastFails = brain.FailedPickups;
        Material m = idleMat;
        if (Time.time < _failUntil) m = failMat;
        else if (brain != null && brain.CurrentAction != null && brain.CurrentAction.StartsWith("wash")) m = washMat;
        else if (body.Held != null) m = carryMat;
        else if (brain != null && brain.Failed) m = failMat;
        else if (brain != null && brain.Finished) m = doneMat;
        foreach (var r in statusLights) if (r.sharedMaterial != m) r.sharedMaterial = m;
    }

    /// Step cycle driven by how far the body actually moved (and turned) this frame, so the feet keep pace with
    /// the NavMesh agent at any speed and stop when it stops. Half a cycle is one step.
    void Walk()
    {
        float dt = Time.deltaTime;
        var pos = transform.position; var delta = pos - _lastPos; delta.y = 0f; _lastPos = pos;
        float yaw = transform.eulerAngles.y;
        float turn = Mathf.Abs(Mathf.DeltaAngle(_lastYaw, yaw)) * Mathf.Deg2Rad; _lastYaw = yaw;
        float dist = delta.magnitude;
        if (dist > 0.5f) dist = 0f;                    // warped to a new layout: not a step
        float travel = dist + turn * 0.18f;            // turning on the spot also takes small steps
        float speed = dt > 0f ? travel / dt : 0f;
        _amp = Mathf.MoveTowards(_amp, Mathf.Clamp01(speed / fullStrideSpeed), 3f * dt);
        float h = maxStride * _amp;
        float cycle = Mathf.Max(4f * h, 0.35f);        // stance foot sweeps 2h while the body covers half a cycle
        if (_amp > 0.01f) _phase = Mathf.Repeat(_phase + travel / cycle, 1f);
        Leg(hipL, kneeL, ankleL, _phase, h);
        Leg(hipR, kneeR, ankleR, _phase + 0.5f, h);
    }

    void Leg(Transform hip, Transform knee, Transform ankle, float p, float h)
    {
        if (hip == null || knee == null || ankle == null) return;
        p = Mathf.Repeat(p, 1f);
        float z, lift = 0f;
        if (p < 0.5f) z = Mathf.Lerp(h, -h, p / 0.5f);                       // stance: foot on the floor, sweeps back
        else
        {
            float s = (p - 0.5f) / 0.5f, e = s * s * (3f - 2f * s);          // swing: lift and bring it forward
            z = Mathf.Lerp(-h, h, e); lift = stepLift * _amp * Mathf.Sin(s * Mathf.PI);
        }
        // two-bone IK in the leg's side plane: hip angle from the target direction, knee from the law of cosines
        float dy = hipHeight - (ankleHeight + lift);
        float d = Mathf.Clamp(Mathf.Sqrt(z * z + dy * dy), 0.05f, thighLen + shinLen - 0.001f);
        float toFoot = Mathf.Atan2(z, dy);
        float atHip = Mathf.Acos(Mathf.Clamp((thighLen * thighLen + d * d - shinLen * shinLen) / (2f * thighLen * d), -1f, 1f));
        float atKnee = Mathf.Acos(Mathf.Clamp((thighLen * thighLen + shinLen * shinLen - d * d) / (2f * thighLen * shinLen), -1f, 1f));
        float thigh = (toFoot + atHip) * Mathf.Rad2Deg;  // forward swing of the thigh
        float bend = (Mathf.PI - atKnee) * Mathf.Rad2Deg; // knee flex
        hip.localRotation = Quaternion.Euler(-thigh, 0f, 0f);
        knee.localRotation = Quaternion.Euler(bend, 0f, 0f);
        ankle.localRotation = Quaternion.Euler(thigh - bend, 0f, 0f); // keep the foot flat
    }
}
