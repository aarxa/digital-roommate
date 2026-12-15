using UnityEngine;

/// Cosmetic animation for the roommate robot: head and eyes track what it is doing, wheels roll,
/// the status ring shows its state (cyan idle · amber carrying · green washing · red failed pickup).
public class RobotRig : MonoBehaviour
{
    public RoommateBody body;
    public Transform head, eyeL, eyeR, wheelL, wheelR;
    public Transform leftShoulder, leftUpper, leftSleeve, leftRod, leftElbow, leftHand;
    public Transform fingerA, fingerB;
    public Renderer[] statusLights;
    public Material idleMat, carryMat, washMat, failMat, doneMat;
    public float wheelRadius = 0.09f;

    Vector3 _eyeHomeL, _eyeHomeR, _eyeScale;
    int _lastFails; float _failUntil, _blinkAt, _grip;

    void Start()
    {
        _eyeHomeL = eyeL.localPosition; _eyeHomeR = eyeR.localPosition; _eyeScale = eyeL.localScale;
        body.head = head;
        _blinkAt = Time.time + 2f;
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

        // ----- wheels roll with ground speed
        if (body.agent != null && body.agent.enabled)
        {
            float v = Vector3.Dot(body.agent.velocity, transform.forward);
            float deg = v / wheelRadius * Mathf.Rad2Deg * Time.deltaTime;
            wheelL.Rotate(Vector3.up, -deg, Space.Self); wheelR.Rotate(Vector3.up, -deg, Space.Self);
        }

        // ----- gripper closes when holding something
        _grip = Mathf.MoveTowards(_grip, body.Held != null ? 1f : 0f, 4f * Time.deltaTime);
        float gap = Mathf.Lerp(0.055f, 0.04f, _grip);
        fingerA.localPosition = new Vector3(-gap, fingerA.localPosition.y, fingerA.localPosition.z);
        fingerB.localPosition = new Vector3(gap, fingerB.localPosition.y, fingerB.localPosition.z);

        // ----- idle left arm: same two-bone solver, hand resting by the hip
        leftHand.position = leftShoulder.position + transform.TransformVector(new Vector3(-0.04f, -0.55f, 0.16f + Mathf.Sin(Time.time * 1.3f) * 0.015f));
        RoommateBody.SolveArm(leftShoulder.position, leftHand.position, -transform.right * 0.7f - transform.forward * 0.45f - transform.up * 0.35f,
                              body.upperLen, body.foreLen, leftUpper, leftSleeve, leftRod, leftElbow);

        // ----- status ring
        if (brain != null && brain.FailedPickups > _lastFails) _failUntil = Time.time + 1.6f;
        if (brain != null) _lastFails = brain.FailedPickups;
        Material m = idleMat;
        if (Time.time < _failUntil) m = failMat;
        else if (brain != null && brain.CurrentAction != null && brain.CurrentAction.StartsWith("wash")) m = washMat;
        else if (body.Held != null) m = carryMat;
        else if (brain != null && brain.Finished) m = doneMat;
        foreach (var r in statusLights) if (r.sharedMaterial != m) r.sharedMaterial = m;
    }
}
