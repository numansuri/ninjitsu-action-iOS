using UnityEngine;

[DefaultExecutionOrder(20)]
public class DemoBot : MonoBehaviour
{
    public static bool Enabled
    {
        get
        {
            if (System.Environment.GetEnvironmentVariable("NINJA_DEMO") == "1") return true;
            foreach (var a in System.Environment.GetCommandLineArgs()) if (a == "-demo") return true;
            return System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "demo"));
        }
    }
    float think;

    void Awake() => enabled = Enabled;

    void Update()
    {
        var gm = GameManager.I; if (!gm || !gm.playing) return;
        var p = gm.player; if (p.health.Dead) return;
        Ninja target = null; float best = float.MaxValue; int close = 0;
        foreach (var n in gm.ninjas)
        {
            if (n.health.Dead) continue;
            float d = Vector3.Distance(n.transform.position, p.transform.position);
            if (d < 3.5f) close++;
            if (d < best) { best = d; target = n; }
        }
        if (!target) { p.moveInput = new Vector2(0, 0.6f); return; }
        Vector3 to = target.transform.position - p.transform.position; to.y = 0;
        float yawTo = Mathf.DeltaAngle(p.cam.yaw, Quaternion.LookRotation(to).eulerAngles.y);
        p.cam.yaw += yawTo * Time.deltaTime * 1.5f;
        Vector3 direction = Quaternion.Inverse(p.cam.PlanarRotation) * to.normalized;
        p.moveInput = best > 1.15f ? new Vector2(direction.x, direction.z) : Vector2.zero;
        think -= Time.deltaTime;
        if (think <= 0)
        {
            think = 0.35f;
            p.SelectStyle(close >= 3 ? FightingStyle.Sword : FightingStyle.Unarmed);
            if (target.Telegraphing && best < 2.5f) p.QueueDodge();
            else if (best < 1.7f) p.QueueAttack(close >= 3 ? AttackButton.Heavy : AttackButton.Light);
        }
    }
}
