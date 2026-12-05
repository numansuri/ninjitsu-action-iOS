using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

[DefaultExecutionOrder(32)]
public sealed class HeroNeuralLighting : MonoBehaviour
{
    const string Setting = "hero_neural_lighting";
    const float UpdateInterval = 1f / 12f;
    static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Hero neural light probe");
    static readonly int SkyDirection = Shader.PropertyToID("_HeroSkyDirection");
    static readonly int SkyColor = Shader.PropertyToID("_HeroSkyColor");
    static readonly int GroundColor = Shader.PropertyToID("_HeroGroundColor");

    [SerializeField] HeroLightingModel model;

    sealed class Target
    {
        public Renderer renderer;
        public MaterialPropertyBlock originalProperties;
    }

    readonly List<Target> targets = new List<Target>();
    readonly float[] features = new float[HeroLightingModel.InputCount];
    readonly float[] hidden = new float[HeroLightingModel.HiddenCount];
    readonly float[] output = new float[HeroLightingModel.OutputCount];
    MaterialPropertyBlock properties;
    Terrain terrain;
    Transform chest;
    float nextUpdate;
    Vector4 prediction;
    bool hasPrediction;

    public bool Available => model && model.Ready;
    public bool Active { get; private set; }
    public float SkyVisibility => prediction.x;
    public int Evaluations { get; private set; }

    void Awake()
    {
        CacheRenderers();
        SetActive(PlayerPrefs.GetInt(Setting, 1) != 0);
    }

    void Update()
    {
        if (Active && Time.unscaledTime >= nextUpdate)
        {
            nextUpdate = Time.unscaledTime + UpdateInterval;
            RefreshProbe();
        }
    }

    void OnDisable()
    {
        if (Active) RestoreRenderers();
    }

    void OnEnable()
    {
        if (Active) hasPrediction = false;
    }

    public void Configure(HeroLightingModel trainedModel) => model = trainedModel;

    public void SetPreference(bool enabled)
    {
        SetActive(enabled);
        PlayerPrefs.SetInt(Setting, Active ? 1 : 0);
    }

    public void SetActive(bool enabled)
    {
        bool requested = enabled && Available;
        if (Active == requested) return;
        Active = requested;
        hasPrediction = false;
        nextUpdate = 0f;
        if (!Active) RestoreRenderers();
    }

    void CacheRenderers()
    {
        properties = new MaterialPropertyBlock();
        terrain = Terrain.activeTerrain;
        var animator = GetComponentInChildren<Animator>();
        if (!animator || !animator.isHuman) return;
        chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        foreach (var target in animator.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var material in target.sharedMaterials)
            {
                if (!material || !material.HasProperty(SkyDirection)) continue;
                var original = new MaterialPropertyBlock();
                target.GetPropertyBlock(original);
                targets.Add(new Target { renderer = target, originalProperties = original });
                break;
            }
        }
    }

    public void RefreshProbe()
    {
        if (!Active) return;
        using (UpdateMarker.Auto())
        {
            if (properties == null) CacheRenderers();
            Vector3 origin = chest ? chest.position : transform.position + Vector3.up * 1.25f;
            model.Gather(origin, terrain, features);
            model.Predict(features, hidden, output);
            Evaluations++;
            var probeState = new Vector4(output[0], output[1], output[2], features[0]);
            prediction = hasPrediction ? Vector4.Lerp(prediction, probeState, 0.42f) : probeState;
            hasPrediction = true;
            ApplyProbe();
        }
    }

    void ApplyProbe()
    {
        // The inputs modulate diffuse irradiance in the hero's existing forward pass.
        float sky = prediction.x;
        Vector3 opening = new Vector3(prediction.y * 2f - 1f, 0.58f, prediction.z * 2f - 1f).normalized;
        var ambient = new Vector4(opening.x, opening.y, opening.z, Mathf.Lerp(0.43f, 0.93f, sky));
        var blueSky = new Vector3(0.24f, 0.37f, 0.62f) * Mathf.Lerp(0.10f, 0.99f, sky);
        var ground = Vector3.Lerp(new Vector3(0.41f, 0.25f, 0.12f), new Vector3(0.18f, 0.32f, 0.12f), prediction.w)
            * Mathf.Lerp(0.48f, 0.80f, sky);

        foreach (var target in targets)
        {
            var renderer = target.renderer;
            if (!renderer) continue;
            renderer.GetPropertyBlock(properties);
            properties.SetVector(SkyDirection, ambient);
            properties.SetVector(SkyColor, blueSky);
            properties.SetVector(GroundColor, ground);
            renderer.SetPropertyBlock(properties);
        }
    }

    void RestoreRenderers()
    {
        foreach (var target in targets)
        {
            if (!target.renderer) continue;
            target.renderer.SetPropertyBlock(target.originalProperties);
        }
    }
}
