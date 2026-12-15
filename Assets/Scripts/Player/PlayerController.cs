using UnityEngine;

/// "You": WASD to walk, hold right mouse to look around.
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public Transform cam;
    public float speed = 3f;
    public float lookSensitivity = 0.15f;

    CharacterController _cc;
    float _pitch, _vy;

    void Awake() { _cc = GetComponent<CharacterController>(); }

    void Update()
    {
        if (DemoController.I != null && DemoController.I.EvalRunning) return;

        if (In.MouseHeld(1))
        {
            var d = In.MouseDelta();
            transform.Rotate(0f, d.x * lookSensitivity, 0f);
            _pitch = Mathf.Clamp(_pitch - d.y * lookSensitivity, -80f, 80f);
            cam.localEulerAngles = new Vector3(_pitch, 0f, 0f);
        }

        var m = In.Move();
        var v = (transform.forward * m.y + transform.right * m.x) * speed;
        _vy = _cc.isGrounded ? -1f : _vy - 9.8f * Time.deltaTime;
        v.y = _vy;
        _cc.Move(v * Time.deltaTime);
    }

    public void Teleport(Vector3 p, float yaw)
    {
        _cc.enabled = false;
        transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
        _pitch = 10f; cam.localEulerAngles = new Vector3(_pitch, 0f, 0f);
        _cc.enabled = true;
    }
}
