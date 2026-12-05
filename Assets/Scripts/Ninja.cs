using System.Collections;
using UnityEngine;

public enum NinjaKind { Blade, Thrower, Elite }

public class Ninja : MonoBehaviour
{
    public NinjaKind kind;
    public Anim anim;
    public Health health;
    public Renderer bladeRenderer;
    public GameObject shurikenPrefab;
    public float radius = 0.4f;
    public float speed = 4.6f;
    public float damage = 14f;
    CharacterController cc;
    float vy, cooldown, strafeDir = 1f, strafeTimer;
    bool busy;
    Coroutine action;
    Material bladeMat;
    public bool Telegraphing { get; private set; }
    internal Vector3 OverheadPosition => transform.TransformPoint(cc.center + Vector3.up * (cc.height * 0.5f + 0.27f));

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        if (bladeRenderer && !bladeMat) SetBladeRenderer(bladeRenderer);
        cooldown = Random.Range(0.8f, 2f);
        health.Died += () => { if (action != null) StopCoroutine(action); StartCoroutine(Die()); };
    }

    public void SetBladeRenderer(Renderer blade)
    {
        bladeRenderer = blade;
        bladeMat = blade.material;
    }

    public bool TakeHit(float dmg, Vector3 from, float knock)
    {
        if (!health.Hit(dmg, from)) return false;
        Fx.Blood(transform.position + Vector3.up * 1.2f);
        Fx.Sparks(transform.position + Vector3.up * 1.2f, 8);
        if (!health.Dead && !(kind == NinjaKind.Elite && knock < 2f && busy)) Act(Stagger(from, knock));
        return true;
    }

    void Update()
    {
        if (health.Dead) return;
        var p = GameManager.I.player;
        Vector3 to = p.transform.position - transform.position; to.y = 0;
        float dist = to.magnitude;
        cooldown -= Time.deltaTime;
        if (busy) return;
        if (p.health.Dead) { anim.Locomotion(0); Gravity(Vector3.zero); return; }

        Vector3 dir = to.normalized;
        Vector3 vel = Vector3.zero;
        float want = kind == NinjaKind.Thrower ? 9f : 1.7f;
        strafeTimer -= Time.deltaTime;
        if (strafeTimer <= 0) { strafeTimer = Random.Range(1.2f, 3f); strafeDir = Random.value > 0.5f ? 1 : -1; }

        if (dist > want + 0.5f) vel = dir * speed;
        else if (kind == NinjaKind.Thrower && dist < want - 3f) vel = -dir * speed * 0.6f;
        else vel = Vector3.Cross(Vector3.up, dir) * strafeDir * 1.4f;

        foreach (var o in GameManager.I.ninjas)
        {
            if (o == this || o.health.Dead) continue;
            Vector3 d = transform.position - o.transform.position; d.y = 0;
            float m = d.magnitude;
            if (m < 1.4f && m > 0.01f) vel += d / m * (1.4f - m) * 4f;
        }

        FacePlayer(dir, 8f);
        Gravity(vel);
        float s = vel.magnitude / speed;
        anim.Locomotion(s > 0.5f ? 0.9f : s * 0.6f);

        if (cooldown <= 0)
        {
            if (kind != NinjaKind.Thrower && dist < 2.4f && GameManager.I.TryTakeAttackToken(this)) Act(Slash());
            else if (kind == NinjaKind.Thrower && dist < 16f && dist > 3f) Act(Throw());
            else if (kind == NinjaKind.Thrower && dist <= 3f && GameManager.I.TryTakeAttackToken(this)) Act(Slash());
        }
    }

    void FacePlayer(Vector3 direction, float turnRate)
    {
        if (direction.sqrMagnitude < 0.0001f) return;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), Time.deltaTime * turnRate);
    }

    void Gravity(Vector3 h)
    {
        if (cc.isGrounded && vy < 0) vy = -2f;
        vy += -22f * Time.deltaTime;
        cc.Move((h + Vector3.up * vy) * Time.deltaTime);
    }

    void Act(IEnumerator r) { if (action != null) StopCoroutine(action); SetGlow(false); action = StartCoroutine(Wrap(r)); }
    IEnumerator Wrap(IEnumerator r) { busy = true; yield return r; busy = false; action = null; GameManager.I.ReleaseAttackToken(this); }

    void SetGlow(bool on)
    {
        Telegraphing = on;
        if (on) CombatAudio.Play(CombatSound.Warning, transform.position);
        if (!bladeMat) return;
        bladeMat.EnableKeyword("_EMISSION");
        bladeMat.SetColor("_EmissionColor", on ? new Color(3f, 0.25f, 0.1f) : Color.black);
    }

    IEnumerator Slash()
    {
        string clip = kind == NinjaKind.Elite ? "Sword_Heavy_Combo" : "Sword_Regular_A";
        float sp = kind == NinjaKind.Elite ? 1.1f : 1.0f;
        anim.Play(clip, 0.1f, sp * 0.35f);
        SetGlow(true);
        float wind = kind == NinjaKind.Elite ? 0.75f : 0.55f, e = 0;
        var p = GameManager.I.player;
        while (e < wind)
        {
            e += Time.deltaTime;
            Vector3 d = p.transform.position - transform.position; d.y = 0;
            FacePlayer(d, 6f);
            Gravity(Vector3.zero);
            yield return null;
        }
        anim.animator.SetFloat("ActionSpeed", sp * 1.4f);
        SetGlow(false);
        e = 0; bool hit = false;
        while (e < 0.45f)
        {
            e += Time.deltaTime;
            Gravity(transform.forward * (e < 0.15f ? 4f : 0f));
            if (!hit && e > 0.12f)
            {
                hit = true;
                if (CanReachWithSlash(p.transform.position)) p.TakeHit(damage, transform.position);
                else if (p.DodgeCounterWindow && CanReachWithSlash(p.DodgeOrigin)) p.RewardDodge();
            }
            yield return null;
        }
        anim.Locomotion(0, 0.25f);
        e = 0; while (e < 0.5f) { e += Time.deltaTime; Gravity(Vector3.zero); yield return null; }
        cooldown = Random.Range(1.6f, 3.2f);
    }

    bool CanReachWithSlash(Vector3 point)
    {
        Vector3 direction = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
        return direction.sqrMagnitude < 2.6f * 2.6f && Vector3.Angle(transform.forward, direction) < 70f
            && !Physics.Linecast(transform.position + Vector3.up, point + Vector3.up, World.GroundLayers, QueryTriggerInteraction.Ignore);
    }

    IEnumerator Throw()
    {
        anim.Play("OverhandThrow", 0.1f, 1.1f);
        SetGlow(true);
        float len = anim.Length("OverhandThrow") / 1.1f, e = 0; bool thrown = false;
        var p = GameManager.I.player;
        while (e < len * 0.8f)
        {
            e += Time.deltaTime;
            Vector3 d = p.transform.position - transform.position; d.y = 0;
            FacePlayer(d, 8f);
            Gravity(Vector3.zero);
            if (!thrown && e > len * 0.45f)
            {
                thrown = true;
                SetGlow(false);
                Vector3 from = transform.position + Vector3.up * 1.5f + transform.forward * 0.6f;
                Vector3 aim = p.transform.position + Vector3.up * 1.1f;
                var s = Instantiate(shurikenPrefab, from, Quaternion.identity).GetComponent<Shuriken>();
                s.velocity = (aim - from).normalized * 19f;
                s.gameObject.SetActive(true);
            }
            yield return null;
        }
        cooldown = Random.Range(2.2f, 3.8f);
    }

    IEnumerator Stagger(Vector3 from, float knock)
    {
        Vector3 away = transform.position - from; away.y = 0; away.Normalize();
        anim.Play(knock >= 2f ? "Hit_Knockback" : "Hit_Chest", 0.05f, 1.2f);
        float e = 0, dur = knock >= 2f ? 0.9f : 0.5f;
        while (e < dur) { e += Time.deltaTime; Gravity(away * knock * 3f * (1f - e / dur)); yield return null; }
        cooldown = Mathf.Max(cooldown, 0.4f);
    }

    IEnumerator Die()
    {
        SetGlow(false);
        GameManager.I.OnNinjaKilled(this);
        anim.Play("Death01", 0.08f);
        cc.enabled = false;
        yield return new WaitForSeconds(3f);
        float e = 0; Vector3 start = transform.position;
        while (e < 1.5f) { e += Time.deltaTime; transform.position = start + Vector3.down * e; yield return null; }
        Destroy(gameObject);
    }
}
