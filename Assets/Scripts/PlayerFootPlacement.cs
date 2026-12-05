using UnityEngine;

[RequireComponent(typeof(Animator))]
public class PlayerFootPlacement : MonoBehaviour
{
    Animator animator;
    Anim animationDriver;
    Player player;
    CharacterController controller;
    float pelvisOffset;

    void Awake()
    {
        animator = GetComponent<Animator>();
        animationDriver = GetComponentInParent<Anim>();
        player = GetComponentInParent<Player>();
        controller = GetComponentInParent<CharacterController>();
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (player.KickProgress >= 0f)
        {
            PoseKick(player.KickProgress);
            pelvisOffset = 0f;
            return;
        }
        float strength = animationDriver.IsLocomotion ? 1f : 0f;
        if (animationDriver.Current == "Roll")
            strength = Ramp(0.57f, 0.67f, animator.GetCurrentAnimatorStateInfo(layerIndex).normalizedTime);
        if (!controller.isGrounded || strength <= 0f)
        {
            pelvisOffset = 0f;
            return;
        }

        float minNormalY = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
        float left = PlantFoot(AvatarIKGoal.LeftFoot, animator.leftFeetBottomHeight, minNormalY, strength);
        float right = PlantFoot(AvatarIKGoal.RightFoot, animator.rightFeetBottomHeight, minNormalY, strength);
        float target = Mathf.Clamp(Mathf.Min(left, right), -0.12f, 0f);
        pelvisOffset = Mathf.MoveTowards(pelvisOffset, target, 1.8f * Time.deltaTime);
        animator.bodyPosition += Vector3.up * pelvisOffset;
    }

    void PoseKick(float phase)
    {
        float weight = Ramp(0.02f, 0.22f, phase) * (1f - Ramp(0.56f, 0.89f, phase));
        float reach = Ramp(0.24f, 0.44f, phase) * (1f - Ramp(0.55f, 0.71f, phase));
        var root = player.transform;
        Vector3 ankle = root.TransformPoint(new Vector3(0.16f, 0.54f + 0.29f * reach, 0.24f + 0.61f * reach));
        animator.bodyPosition -= root.forward * (0.10f * weight);
        animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, weight);
        animator.SetIKPosition(AvatarIKGoal.RightFoot, ankle);
        if (controller.isGrounded)
            PlantFoot(AvatarIKGoal.LeftFoot, animator.leftFeetBottomHeight, Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad));
    }

    static float Ramp(float from, float to, float phase) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, phase));

    float PlantFoot(AvatarIKGoal goal, float soleHeight, float minNormalY, float strength = 1f)
    {
        Vector3 ankle = animator.GetIKPosition(goal);
        float lift = ankle.y - soleHeight - controller.transform.position.y;
        // The weight fades out as the animation lifts a foot into its swing phase.
        float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.20f, lift));
        Vector3 probe = ankle + Vector3.up * 0.22f;
        if (!Physics.Raycast(probe, Vector3.down, out var hit, 0.64f, World.GroundLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < minNormalY)
            return 0f;

        float offset = Mathf.Clamp(hit.point.y + soleHeight / hit.normal.y + 0.01f - ankle.y, -0.24f, 0.20f);
        // Lift a swinging boot if the terrain rises into its path.
        weight = Mathf.Max(weight, Mathf.InverseLerp(0f, 0.08f, offset)) * strength;
        if (weight <= 0f) return 0f;

        Quaternion footRotation = animator.GetIKRotation(goal);
        Quaternion slopeRotation = Quaternion.FromToRotation(footRotation * Vector3.up, hit.normal);
        animator.SetIKPositionWeight(goal, weight);
        animator.SetIKRotationWeight(goal, weight);
        animator.SetIKPosition(goal, ankle + Vector3.up * offset);
        animator.SetIKRotation(goal, slopeRotation * footRotation);
        return offset * weight;
    }
}
