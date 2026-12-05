public enum FightingStyle { Unarmed, Sword, Nunchaku }
public enum AttackButton { Light, Heavy }

internal enum StrikePart { LeftHand, RightHand, RightBoot, Sword, Nunchaku }

internal readonly struct StrikeWindow
{
    public readonly float Start, End, Damage, Knockback;
    public readonly StrikePart Part;

    public StrikeWindow(float start, float end, StrikePart part, float damage, float knockback)
    {
        Start = start;
        End = end;
        Part = part;
        Damage = damage;
        Knockback = knockback;
    }
}

internal sealed class CombatMove
{
    public readonly string Animation, FollowUp;
    public readonly float Duration, AssistRange, StepSpeed, ContactRadius;
    public readonly bool HitsGroups;
    public readonly StrikeWindow[] Windows;

    public CombatMove(string animation, float duration, float assistRange, float stepSpeed, float contactRadius,
        bool hitsGroups, StrikeWindow window, string followUp = null, StrikeWindow? second = null)
    {
        Animation = animation;
        FollowUp = followUp;
        Duration = duration;
        AssistRange = assistRange;
        StepSpeed = stepSpeed;
        ContactRadius = contactRadius;
        HitsGroups = hitsGroups;
        Windows = second.HasValue ? new[] { window, second.Value } : new[] { window };
    }
}

internal static class CombatMoves
{
    public const string KickPose = "Unarmed_Kick";

    static readonly CombatMove[] Unarmed =
    {
        new CombatMove("Punch_Jab", 0.34f, 1.45f, 1.2f, 0.24f, false, new StrikeWindow(0.27f, 0.52f, StrikePart.LeftHand, 13, 0.45f)),
        new CombatMove("Punch_Cross", 0.41f, 1.5f, 1.25f, 0.25f, false, new StrikeWindow(0.29f, 0.56f, StrikePart.RightHand, 18, 0.85f))
    };

    static readonly CombatMove[] Sword =
    {
        new CombatMove("Sword_Regular_A", 0.51f, 2.15f, 1.35f, 0.26f, true, new StrikeWindow(0.27f, 0.54f, StrikePart.Sword, 25, 0.75f)),
        new CombatMove("Sword_Regular_B", 0.52f, 2.15f, 1.35f, 0.26f, true, new StrikeWindow(0.25f, 0.55f, StrikePart.Sword, 26, 0.8f)),
        new CombatMove("Sword_Regular_C", 0.64f, 2.2f, 1.45f, 0.28f, true, new StrikeWindow(0.29f, 0.57f, StrikePart.Sword, 32, 1.25f))
    };

    static readonly CombatMove[] Nunchaku =
    {
        new CombatMove("Punch_Cross", 0.37f, 1.75f, 1.05f, 0.22f, false, new StrikeWindow(0.22f, 0.64f, StrikePart.Nunchaku, 15, 0.6f)),
        new CombatMove("Punch_Cross", 0.39f, 1.75f, 1.05f, 0.23f, false, new StrikeWindow(0.29f, 0.66f, StrikePart.Nunchaku, 17, 0.75f))
    };

    static readonly CombatMove Kick = new CombatMove(KickPose, 0.63f, 1.65f, 0.65f, 0.28f, false,
        new StrikeWindow(0.37f, 0.59f, StrikePart.RightBoot, 24, 2.2f));
    static readonly CombatMove Cleave = new CombatMove("Sword_Attack", 0.83f, 2.35f, 1.55f, 0.32f, true,
        new StrikeWindow(0.24f, 0.69f, StrikePart.Sword, 38, 2.0f));
    static readonly CombatMove Flurry = new CombatMove("Punch_Cross", 0.79f, 1.9f, 0.95f, 0.25f, false,
        new StrikeWindow(0.11f, 0.36f, StrikePart.Nunchaku, 13, 0.45f), "Punch_Cross",
        new StrikeWindow(0.56f, 0.77f, StrikePart.Nunchaku, 17, 1.1f));

    public static CombatMove Get(FightingStyle style, AttackButton button, int combo)
    {
        if (button == AttackButton.Heavy)
            return style == FightingStyle.Sword ? Cleave : style == FightingStyle.Nunchaku ? Flurry : Kick;

        var chain = style == FightingStyle.Sword ? Sword : style == FightingStyle.Nunchaku ? Nunchaku : Unarmed;
        return chain[combo % chain.Length];
    }

    public static (string Light, string Heavy) Labels(FightingStyle style) => style switch
    {
        FightingStyle.Sword => ("Slash", "Cleave"),
        FightingStyle.Nunchaku => ("Strike", "Flurry"),
        _ => ("Punch", "Kick")
    };
}
