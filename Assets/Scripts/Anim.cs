using System.Collections.Generic;
using UnityEngine;

public class Anim : MonoBehaviour
{
    public Animator animator;
    readonly Dictionary<string, float> lengths = new Dictionary<string, float>();
    string current = "";

    void Awake()
    {
        if (!animator) animator = GetComponentInChildren<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        foreach (var c in animator.runtimeAnimatorController.animationClips) lengths[c.name.Substring(c.name.LastIndexOf('|') + 1)] = c.length;
    }

    public float Length(string clip) => lengths.TryGetValue(clip, out var l) ? l : 0.8f;

    public void Play(string state, float fade = 0.12f, float speed = 1f)
    {
        animator.SetFloat("ActionSpeed", speed);
        animator.CrossFadeInFixedTime(state, fade, 0, 0f);
        current = state;
    }

    public void Locomotion(float speed01, float fade = 0.2f, bool unarmed = false)
    {
        animator.SetFloat("Speed", speed01, 0.1f, Time.deltaTime);
        string state = unarmed ? "UnarmedLocomotion" : "Locomotion";
        if (current != state)
        {
            animator.CrossFadeInFixedTime(state, fade, 0);
            current = state;
        }
    }

    public bool IsLocomotion => current == "Locomotion" || current == "UnarmedLocomotion";
    public string Current => current;
}
