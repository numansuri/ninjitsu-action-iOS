using UnityEngine;

public class CameraRig : MonoBehaviour
{
    public Transform target;
    public float yaw, pitch = 14f;
    public float distance = 5.2f;
    public float height = 1.55f;
    public LayerMask obstacles;
    public float lookSensitivity = 0.18f;
    public Quaternion PlanarRotation => Quaternion.Euler(0f, yaw, 0f);
    public Camera ViewCamera { get; private set; }
    float currentDist;
    Vector3 shake;
    float shakeT;

    void Awake() => ViewCamera = GetComponent<Camera>();
    void Start() { currentDist = distance; if (target) yaw = target.eulerAngles.y; }

    public void Look(Vector2 delta)
    {
        yaw += delta.x * lookSensitivity;
        pitch = Mathf.Clamp(pitch - delta.y * lookSensitivity * 0.7f, -10f, 55f);
    }

    public void Shake(float amount) { shakeT = Mathf.Max(shakeT, amount); }

    void LateUpdate()
    {
        if (!target) return;
        Vector3 pivot = target.position + Vector3.up * height;
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
        Vector3 dir = rot * Vector3.back;
        float want = distance;
        if (Physics.SphereCast(pivot, 0.25f, dir, out var hit, distance, obstacles, QueryTriggerInteraction.Ignore))
            want = Mathf.Max(0.8f, hit.distance - 0.1f);
        currentDist = want < currentDist ? want : Mathf.Lerp(currentDist, want, Time.deltaTime * 3f);
        shakeT = Mathf.MoveTowards(shakeT, 0f, Time.deltaTime * 1.5f);
        shake = Random.insideUnitSphere * shakeT * 0.15f;
        Vector3 pos = pivot + dir * currentDist + rot * new Vector3(0.45f, 0, 0) + shake;
        float ground = Terrain.activeTerrain ? Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y + 0.3f : pos.y;
        if (pos.y < ground) pos.y = ground;
        transform.SetPositionAndRotation(pos, rot);
    }
}
