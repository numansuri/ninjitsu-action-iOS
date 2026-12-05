using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(30)]
public class Player : MonoBehaviour
{
    const float WalkInput = 0.6f;
    const float TurnSpeed = 720f;
    const float GroundSnapDistance = 0.30f;
    const float FallAnimationDelay = 0.10f;
    const float InputBuffer = 0.12f;
    const float FollowUpTime = 0.5f;
    const float RollAnimationSpeed = 1.65f;
    const float RollProtectionTime = 0.24f;

    // The in-place clip pushes off near the start and plants its feet at 60%.
    static readonly AnimationCurve RollTravel = new AnimationCurve(
        new Keyframe(0.02f, 0f, 0f, 0f),
        new Keyframe(0.08f, 0.17f, 1.85f, 1.85f),
        new Keyframe(0.27f, 0.47f, 1.85f, 1.85f),
        new Keyframe(0.49f, 0.84f, 1.75f, 1.75f),
        new Keyframe(0.60f, 1f, 0f, 0f));

    public Anim anim;
    public Health health;
    public CameraRig cam;
    internal KatanaMount weaponMount;
    public float walkSpeed = 2.2f, runSpeed = 6.2f, rollSpeed = 8.5f;
    public float gravity = -22f, jumpVel = 8f;
    public Vector2 moveInput, lookInput;
    public bool jumpPressed;
    public FightingStyle Style { get; private set; }
    public FightingStyle? QueuedStyle { get; private set; }
    public bool CounterReady => Time.time < counterUntil;
    internal bool DodgeCounterWindow => health.invulnerable && !counterEarned;
    internal Vector3 DodgeOrigin { get; private set; }
    CharacterController cc;
    Transform leftHand, rightHand, rightToes;
    float vy, timeOffGround;
    bool busy, airborne, counterEarned;
    int combo;
    float comboUntil, regenDelay, attackInputUntil, dodgeInputUntil, counterUntil;
    AttackButton? queuedAttack;
    Coroutine action, hitPause;
    CombatMove activeMove;
    float attackTime, priorAttackTime, damageMultiplier;
    int hitWindow;
    Vector3 priorStrikeStart, priorStrikeEnd;
    StrikePart priorStrikePart;
    bool hasStrikeSample;
    readonly Collider[] overlaps = new Collider[32];
    readonly HashSet<Ninja> strikeTargets = new HashSet<Ninja>();
    readonly HashSet<Ninja> hitTargets = new HashSet<Ninja>();

    internal float KickProgress => activeMove?.Animation == CombatMoves.KickPose ? attackTime : -1f;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        anim.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        leftHand = anim.animator.GetBoneTransform(HumanBodyBones.LeftHand);
        rightHand = anim.animator.GetBoneTransform(HumanBodyBones.RightHand);
        rightToes = anim.animator.GetBoneTransform(HumanBodyBones.RightToes);
        anim.animator.gameObject.AddComponent<PlayerFootPlacement>();
        health.Damaged += (a, from) =>
        {
            cam.Shake(0.6f);
            Fx.Blood(transform.position + Vector3.up * 1.2f);
            GameManager.I.Haptic();
            regenDelay = 4f;
            counterEarned = false;
            counterUntil = 0f;
            if (!health.Dead && anim.Current != "Hit_Chest")
            {
                combo = 0;
                queuedAttack = null;
                StartAction(HitReact());
            }
        };
        health.Died += () =>
        {
            queuedAttack = null;
            QueuedStyle = null;
            counterEarned = false;
            counterUntil = 0f;
            StartAction(Die());
        };
    }

    public void TakeHit(float dmg, Vector3 from)
    {
        RewardDodge();
        health.Hit(dmg, from);
    }

    internal void RewardDodge()
    {
        if (!DodgeCounterWindow) return;
        counterEarned = true;
        Fx.Sparks(transform.position + Vector3.up, 12, new Color(0.55f, 0.85f, 1f));
        CombatAudio.Play(CombatSound.Counter, transform.position);
        GameManager.I.Haptic();
    }

    public void QueueAttack(AttackButton button)
    {
        if (health.Dead) return;
        queuedAttack = button;
        attackInputUntil = Time.unscaledTime + InputBuffer;
    }

    public void QueueDodge() => dodgeInputUntil = Time.unscaledTime + InputBuffer;

    public void SelectStyle(FightingStyle style)
    {
        if (health.Dead) return;
        if (style == Style) { QueuedStyle = null; return; }
        if (busy || airborne) { QueuedStyle = style; return; }
        EquipStyle(style);
    }

    void EquipStyle(FightingStyle style)
    {
        Style = style;
        QueuedStyle = null;
        combo = 0;
        weaponMount.Equip(style);
    }

    public void Respawn(Vector3 pos)
    {
        StopAllCoroutines(); action = hitPause = null;
        busy = airborne = counterEarned = false;
        vy = timeOffGround = regenDelay = dodgeInputUntil = counterUntil = 0f;
        queuedAttack = null;
        ClearAttack();
        EquipStyle(FightingStyle.Unarmed);
        moveInput = lookInput = Vector2.zero;
        jumpPressed = false;
        health.invulnerable = false; health.ResetFull();
        Time.timeScale = 1f;
        cc.enabled = false; transform.position = pos; cc.enabled = true;
        anim.Locomotion(0, 0.05f, true);
        anim.animator.Play("UnarmedLocomotion", 0, 0f);
    }

    void Update()
    {
        if (health.Dead) { ApplyGravity(Vector3.zero); return; }
        cam.Look(lookInput);
        if (Time.time >= comboUntil && !busy) combo = 0;
        if (Time.unscaledTime > attackInputUntil) queuedAttack = null;
        regenDelay -= Time.deltaTime;
        if (regenDelay <= 0) health.Heal(3f * Time.deltaTime);

        Vector2 input = Vector2.ClampMagnitude(moveInput, 1f);
        float magnitude = input.magnitude;
        Vector3 heading = cam.PlanarRotation * new Vector3(input.x, 0f, input.y).normalized;

        if (!busy)
        {
            if (cc.isGrounded && !airborne)
            {
                if (QueuedStyle.HasValue) EquipStyle(QueuedStyle.Value);
                if (dodgeInputUntil > Time.unscaledTime)
                {
                    dodgeInputUntil = 0f;
                    queuedAttack = null;
                    StartAction(Roll(magnitude > 0.1f ? heading : transform.forward));
                }
                else if (queuedAttack.HasValue)
                {
                    AttackButton button = queuedAttack.Value;
                    queuedAttack = null;
                    var move = CombatMoves.Get(Style, button, combo);
                    combo = button == AttackButton.Light ? combo + 1 : 0;
                    Vector3 aim = magnitude > 0.1f ? heading : cam.PlanarRotation * Vector3.forward;
                    StartAction(Attack(move, aim, button == AttackButton.Light && CounterReady));
                }
                else if (jumpPressed) { vy = jumpVel; airborne = true; anim.Play("NinjaJump_Start", 0.08f); }
            }
        }

        if (!busy)
        {
            float walk = Mathf.InverseLerp(0f, WalkInput, magnitude);
            float run = Mathf.InverseLerp(WalkInput, 1f, magnitude);
            float speed = walk * walkSpeed + run * (runSpeed - walkSpeed);
            if (magnitude > 0.05f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading), TurnSpeed * Time.deltaTime);
            Vector3 velocity = ApplyGravity(heading * speed);
            if (timeOffGround >= FallAnimationDelay) airborne = true;
            if (airborne)
            {
                if (cc.isGrounded && vy <= 0) { airborne = false; anim.Play("NinjaJump_Land", 0.05f); StartAction(Lock(0.15f)); }
                else if (anim.Current != "NinjaJump_Idle_Loop" && vy < 2f) anim.Play("NinjaJump_Idle_Loop", 0.2f);
            }
            else
            {
                float actualSpeed = Vector3.Dot(velocity, heading);
                float walkBlend = Mathf.InverseLerp(0f, walkSpeed, actualSpeed);
                float runBlend = Mathf.InverseLerp(walkSpeed, runSpeed, actualSpeed);
                anim.Locomotion(walkBlend * 0.3f + runBlend * 0.7f, unarmed: Style != FightingStyle.Sword);
            }
        }
        jumpPressed = false;
    }

    Vector3 ApplyGravity(Vector3 horizontal)
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return Vector3.zero;
        bool wasGrounded = cc.isGrounded;
        if (wasGrounded && vy < 0f) vy = -2f;
        vy += gravity * dt;
        Vector3 start = transform.position;
        CollisionFlags collisions = cc.Move((horizontal + Vector3.up * vy) * dt);
        if (wasGrounded && vy <= 0f && !cc.isGrounded) SnapToGround();
        if (vy > 0f && (collisions & CollisionFlags.Above) != 0) vy = 0f;
        timeOffGround = cc.isGrounded ? 0f : timeOffGround + dt;
        return (transform.position - start) / dt;
    }

    void SnapToGround()
    {
        Vector3 foot = transform.TransformPoint(cc.center - Vector3.up * (cc.height * 0.5f));
        float probeHeight = cc.stepOffset;
        Vector3 origin = foot + Vector3.up * probeHeight;
        if (!Physics.Raycast(origin, Vector3.down, out var hit, probeHeight + GroundSnapDistance, World.GroundLayers, QueryTriggerInteraction.Ignore)) return;
        if (hit.normal.y < Mathf.Cos(cc.slopeLimit * Mathf.Deg2Rad)) return;

        // Use the controller's collision sweep so the snap can't push through a ledge or floor.
        cc.Move(Vector3.down * (Mathf.Max(0f, hit.distance - probeHeight) + cc.skinWidth));
    }

    void StartAction(IEnumerator routine)
    {
        if (action != null) StopCoroutine(action);
        ClearAttack();
        health.invulnerable = false;
        busy = true;
        action = StartCoroutine(FinishAction(routine));
    }

    IEnumerator FinishAction(IEnumerator routine)
    {
        yield return routine;
        if (!health.Dead) busy = false;
        action = null;
    }

    IEnumerator Lock(float duration)
    {
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            yield return null;
            ApplyGravity(Vector3.zero);
        }
    }

    Ninja FindTarget(Vector3 aim, float range)
    {
        Ninja best = null; float bestScore = float.MaxValue;
        foreach (var n in GameManager.I.ninjas)
        {
            if (!n || n.health.Dead) continue;
            Vector3 d = n.transform.position - transform.position; d.y = 0;
            float dist = d.magnitude;
            float angle = Vector3.Angle(aim, d);
            if (dist > range || angle > 48f || !HasLineOfSight(n)) continue;
            float score = dist + angle * 0.025f;
            if (score < bestScore) { bestScore = score; best = n; }
        }
        return best;
    }

    bool HasLineOfSight(Ninja target)
    {
        Vector3 chest = Vector3.up * 1.05f;
        return !Physics.Linecast(transform.position + chest, target.transform.position + chest,
            World.GroundLayers, QueryTriggerInteraction.Ignore);
    }

    IEnumerator Attack(CombatMove move, Vector3 aim, bool counter)
    {
        var target = FindTarget(aim, move.AssistRange + (counter ? 0.35f : 0f));
        if (target)
        {
            Vector3 to = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (to.sqrMagnitude > 0.001f)
                aim = Vector3.RotateTowards(aim, to.normalized, 32f * Mathf.Deg2Rad, 0f);
        }
        transform.rotation = Quaternion.LookRotation(aim);
        activeMove = move;
        damageMultiplier = counter ? 1.35f : 1f;
        if (counter) counterUntil = 0f;
        attackTime = priorAttackTime = 0f;
        hitWindow = -1;
        hasStrikeSample = false;
        PlayAttackAnimation(move.Animation, move.FollowUp == null ? move.Duration : move.Duration * 0.5f);

        while (attackTime < 1f)
        {
            priorAttackTime = attackTime;
            attackTime = Mathf.Min(1f, attackTime + Time.deltaTime / move.Duration);
            if (move.FollowUp != null && priorAttackTime < 0.5f && attackTime >= 0.5f)
                PlayAttackAnimation(move.FollowUp, move.Duration * 0.5f);

            float step = attackTime < move.Windows[0].Start ? move.StepSpeed : 0f;
            if (target && (target.transform.position - transform.position).sqrMagnitude < 0.8f * 0.8f) step = 0f;
            ApplyGravity(transform.forward * step);
            yield return null;
        }
        comboUntil = Time.time + FollowUpTime;
        ClearAttack();
    }

    void PlayAttackAnimation(string clip, float duration)
    {
        anim.Play(clip, 0.045f, anim.Length(clip == CombatMoves.KickPose ? "Idle_Loop" : clip) / duration);
    }

    void ClearAttack()
    {
        activeMove = null;
        hitTargets.Clear();
        if (weaponMount) weaponMount.PoseNunchaku(-1f);
    }

    void LateUpdate()
    {
        var move = activeMove;
        if (move == null) return;
        if (Style == FightingStyle.Nunchaku)
        {
            float phase = move.FollowUp == null ? attackTime : 1f - Mathf.Abs(2f * attackTime - 1f);
            weaponMount.PoseNunchaku(phase);
        }

        for (int i = 0; i < move.Windows.Length; i++)
        {
            var window = move.Windows[i];
            if (priorAttackTime > window.End) continue;
            GetStrikeSegment(window.Part, out var start, out var end);
            if (attackTime >= window.Start)
            {
                if (hitWindow != i) { hitWindow = i; hitTargets.Clear(); }
                if (move.HitsGroups || hitTargets.Count == 0) SampleContact(move, window, start, end);
            }
            priorStrikeStart = start;
            priorStrikeEnd = end;
            priorStrikePart = window.Part;
            hasStrikeSample = true;
            if (attackTime < window.End) break;
        }
    }

    void GetStrikeSegment(StrikePart part, out Vector3 start, out Vector3 end)
    {
        if (part == StrikePart.Sword || part == StrikePart.Nunchaku)
        {
            weaponMount.GetStrikeSegment(part, out start, out end);
            return;
        }
        Transform bone = part == StrikePart.LeftHand ? leftHand : part == StrikePart.RightBoot ? rightToes : rightHand;
        start = bone.position;
        end = start + transform.forward * 0.12f;
    }

    void SampleContact(CombatMove move, StrikeWindow window, Vector3 start, Vector3 end)
    {
        strikeTargets.Clear();
        if (hasStrikeSample && priorStrikePart == window.Part && attackTime > priorAttackTime)
        {
            float from = Mathf.InverseLerp(priorAttackTime, attackTime, window.Start);
            float to = Mathf.InverseLerp(priorAttackTime, attackTime, window.End);
            Vector3 previousTip = Vector3.Lerp(priorStrikeEnd, end, from);
            Vector3 previousBase = Vector3.Lerp(priorStrikeStart, start, from);
            start = Vector3.Lerp(priorStrikeStart, start, to);
            end = Vector3.Lerp(priorStrikeEnd, end, to);
            CollectTargets(previousTip, end, move.ContactRadius);
            CollectTargets((previousTip + previousBase) * 0.5f, (end + start) * 0.5f, move.ContactRadius);
        }
        CollectTargets(start, end, move.ContactRadius);

        Ninja nearest = null;
        float nearestDistance = float.PositiveInfinity;
        bool landed = false;
        foreach (var target in strikeTargets)
        {
            if (!target || target.health.Dead || hitTargets.Contains(target) || !HasLineOfSight(target)) continue;
            if (move.HitsGroups) landed |= ApplyStrike(target, window);
            else
            {
                float distance = (target.transform.position - transform.position).sqrMagnitude;
                if (distance < nearestDistance) { nearestDistance = distance; nearest = target; }
            }
        }
        if (nearest) landed = ApplyStrike(nearest, window);
        if (!landed) return;

        cam.Shake(window.Knockback > 1.4f ? 0.42f : 0.22f);
        CombatAudio.Impact(Style, end);
        GameManager.I.Haptic();
        if (hitPause == null) hitPause = StartCoroutine(HitStop(window.Knockback > 1.4f ? 0.05f : 0.033f));
    }

    void CollectTargets(Vector3 from, Vector3 to, float radius)
    {
        int count = Physics.OverlapCapsuleNonAlloc(from, to, radius, overlaps, 1 << World.CharacterLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (overlaps[i].TryGetComponent(out Ninja target)) strikeTargets.Add(target);
            overlaps[i] = null;
        }
    }

    bool ApplyStrike(Ninja target, StrikeWindow window)
    {
        if (!target.TakeHit(window.Damage * damageMultiplier, transform.position, window.Knockback)) return false;
        hitTargets.Add(target);
        return true;
    }

    IEnumerator Roll(Vector3 dir)
    {
        transform.rotation = Quaternion.LookRotation(dir);
        DodgeOrigin = transform.position;
        counterEarned = false;
        combo = 0;
        anim.Play("Roll", 0.045f, RollAnimationSpeed);
        float duration = anim.Length("Roll") / RollAnimationSpeed;
        float travel = rollSpeed * duration * 0.36f;
        float elapsed = 0f, previous = 0f;
        while (elapsed < duration * 0.85f)
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                elapsed += dt;
                health.invulnerable = elapsed <= RollProtectionTime;
                float distance = RollTravel.Evaluate(elapsed / duration) * travel;
                ApplyGravity(dir * ((distance - previous) / dt));
                previous = distance;
            }
            yield return null;
        }
        health.invulnerable = false;
        if (counterEarned) counterUntil = Time.time + 0.65f;
        counterEarned = false;
    }

    IEnumerator HitReact()
    {
        anim.Play("Hit_Chest", 0.05f, 1.4f);
        float e = 0; while (e < 0.4f) { e += Time.deltaTime; ApplyGravity(-transform.forward * 1.5f); yield return null; }
    }

    IEnumerator Die()
    {
        busy = true;
        anim.Play("Death01", 0.1f);
        yield return new WaitForSeconds(2.2f);
        GameManager.I.GameOver();
    }

    IEnumerator HitStop(float duration)
    {
        Time.timeScale = 0.08f;
        yield return new WaitForSecondsRealtime(duration);
        Time.timeScale = 1f;
        hitPause = null;
    }
}
