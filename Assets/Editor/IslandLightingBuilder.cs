using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class NinjaBuilder
{
    const int ReferenceRays = 40;
    const int TrainingEpochs = 150;
    const int BatchSize = 32;

    [MenuItem("Ninja/Upgrade Island Lighting")]
    public static void UpgradeIslandLighting()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity")
            scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        var terrain = Terrain.activeTerrain;
        var village = GameObject.Find("Village");
        var player = Object.FindAnyObjectByType<Player>();
        if (!terrain || !village || !player) throw new InvalidOperationException("Main must contain the terrain, village, and player.");
        BuildIslandArt(terrain, village.transform, player);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("ISLAND LIGHTING UPGRADE COMPLETE");
    }

    static void BuildIslandArt(Terrain terrain, Transform village, Player player)
    {
        var model = BakeHeroLighting(terrain);
        BuildCoastalArt(terrain, village, model);
        SetTerrainSurface("grass", "leafy_grass", 0.72f, 0.94f, new Vector4(0.78f, 0.88f, 0.67f, 1f));
        SetTerrainSurface("forest", "forest_ground_04", 0.55f, 1f, new Vector4(0.87f, 0.91f, 0.77f, 1f));
        SetTerrainSurface("rock", "aerial_rocks_02", 0.58f, 0.78f, new Vector4(0.81f, 0.82f, 0.83f, 1f), 12f);
        SetTerrainSurface("path", "gravel_road", 0.38f, 0.74f, new Vector4(0.94f, 0.91f, 0.85f, 1f));

        var shader = Shader.Find("Ninja/Hero Lit");
        if (!shader) throw new InvalidOperationException("The hero lighting shader is missing.");
        foreach (var name in new[] { "HeroOutfit", "Skin", "RangerFaceSkin", "RangerFaceEyes", "RangerFaceBrows" })
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/{name}.mat");
            var keywords = material.shaderKeywords;
            material.shader = shader;
            foreach (var keyword in keywords) material.EnableKeyword(keyword);
            EditorUtility.SetDirty(material);
        }
        var light = player.GetComponent<HeroNeuralLighting>();
        if (!light) light = player.gameObject.AddComponent<HeroNeuralLighting>();
        light.Configure(model);
        EditorUtility.SetDirty(light);
    }

    static void SetTerrainSurface(string name, string folder, float smoothness, float normalScale, Vector4 tint,
        float tile = 0f)
    {
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{GEN}/Layer_{name}.terrainlayer");
        layer.maskMapTexture = SurfaceMap($"Island_{name}", $"{TP}/Textures/{folder}");
        layer.maskMapRemapMax = new Vector4(0f, 1f, 1f, smoothness);
        layer.normalScale = normalScale;
        layer.diffuseRemapMax = tint;
        if (tile > 0f) layer.tileSize = Vector2.one * tile;
        EditorUtility.SetDirty(layer);
    }

    static HeroLightingModel BakeHeroLighting(Terrain terrain)
    {
        const string path = GEN + "/HeroLightingModel.asset";
        var model = AssetDatabase.LoadAssetAtPath<HeroLightingModel>(path);
        if (!model)
        {
            model = ScriptableObject.CreateInstance<HeroLightingModel>();
            AssetDatabase.CreateAsset(model, path);
        }
        BuildCanopy(terrain, model);

        Physics.SyncTransforms();
        var rng = new System.Random(6926);
        var samples = new List<LightSample>();
        CollectSamples(terrain, model, rng, samples, 42, 10f, new Vector2(-205, -205));
        CollectSamples(terrain, model, rng, samples, 28, 3.3f, new Vector2(-45, -45));
        CollectSamples(terrain, model, rng, samples, 13, 4f, new Vector2(-66f, -157f));
        TrainLightingModel(model, samples, rng);
        EditorUtility.SetDirty(model);
        return model;
    }

    static void BuildCanopy(Terrain terrain, HeroLightingModel model)
    {
        const int size = HeroLightingModel.CanopySize;
        Vector3 origin = terrain.transform.position;
        var data = terrain.terrainData;
        var prototypes = data.treePrototypes;
        var density = new float[size * size];
        model.terrainBounds = new Vector4(origin.x, origin.z, data.size.x, data.size.z);
        float stepX = data.size.x / (size - 1), stepZ = data.size.z / (size - 1);

        foreach (var tree in data.treeInstances)
        {
            if (!prototypes[tree.prototypeIndex].prefab || prototypes[tree.prototypeIndex].prefab.name.Contains("dead")) continue;
            float tx = tree.position.x * (size - 1), ty = tree.position.z * (size - 1);
            float radius = Mathf.Clamp(tree.widthScale * 2.6f, 4f, 11f);
            int minX = Mathf.Max(0, Mathf.FloorToInt(tx - radius / stepX));
            int minY = Mathf.Max(0, Mathf.FloorToInt(ty - radius / stepZ));
            int maxX = Mathf.Min(size - 1, Mathf.CeilToInt(tx + radius / stepX));
            int maxY = Mathf.Min(size - 1, Mathf.CeilToInt(ty + radius / stepZ));
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float distance = new Vector2((x - tx) * stepX, (y - ty) * stepZ).magnitude;
                float cover = 0.72f * (1f - SmoothRamp(radius * 0.14f, radius, distance));
                int pixel = y * size + x;
                density[pixel] += (1f - density[pixel]) * cover;
            }
        }

        model.canopy = new byte[size * size];
        for (int i = 0; i < density.Length; i++) model.canopy[i] = Byte(density[i]);
    }

    readonly struct LightSample
    {
        public readonly float[] Inputs;
        public readonly Vector3 Target;
        public LightSample(float[] input, Vector3 target)
        {
            Inputs = input;
            Target = target;
        }
    }

    static void CollectSamples(Terrain terrain, HeroLightingModel model, System.Random rng, List<LightSample> samples,
        int count, float step, Vector2 corner)
    {
        for (int y = 0; y < count; y++)
        for (int x = 0; x < count; x++)
        {
            var point = corner + new Vector2((x + (float)rng.NextDouble()) * step, (y + (float)rng.NextDouble()) * step);
            Vector3 basePosition = GroundPoint(terrain, point);
            if (basePosition.y < World.WaterLevel - 0.15f) continue;
            Vector3 position = basePosition + Vector3.up * 1.25f;
            if (Physics.CheckSphere(position, 0.15f, World.GroundLayers, QueryTriggerInteraction.Ignore)) continue;

            var inputs = new float[HeroLightingModel.InputCount];
            model.Gather(position, terrain, inputs);
            samples.Add(new LightSample(inputs, IntegrateSky(model, position, inputs[0])));
        }
    }

    static Vector3 IntegrateSky(HeroLightingModel model, Vector3 position, float nearbyCanopy)
    {
        const float goldenAngle = 2.39996323f;
        float sum = 0f, east = 0f, north = 0f, weights = 0f;
        for (int i = 0; i < ReferenceRays; i++)
        {
            float y = (i + 0.5f) / ReferenceRays;
            float radius = Mathf.Sqrt(1f - y * y);
            float angle = goldenAngle * i;
            var dir = new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
            float weight = 0.35f + 0.65f * y;
            float visible = model.Visibility(position, dir, nearbyCanopy);
            sum += visible * weight;
            east += (visible - 0.65f) * weight * dir.x;
            north += (visible - 0.65f) * weight * dir.z;
            weights += weight;
        }
        return new Vector3(sum / weights, Mathf.Clamp01(0.5f + 1.5f * east / weights),
            Mathf.Clamp01(0.5f + 1.5f * north / weights));
    }

    static void TrainLightingModel(HeroLightingModel model, List<LightSample> samples, System.Random rng)
    {
        // Hold out a shuffled fifth of the real scene samples for validation.
        for (int i = samples.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (samples[i], samples[j]) = (samples[j], samples[i]);
        }
        int trainingCount = samples.Count * 4 / 5;
        var weights = new float[HeroLightingModel.CoefficientCount];
        var gradients = new float[weights.Length];
        var velocity = new float[weights.Length];
        var hidden = new float[HeroLightingModel.HiddenCount];
        var output = new float[HeroLightingModel.OutputCount];
        var outputErrors = new float[output.Length];
        float bestError = float.PositiveInfinity;
        for (int i = 0; i < weights.Length; i++) weights[i] = 0.82f * ((float)rng.NextDouble() - 0.5f);
        for (int i = 0; i < HeroLightingModel.OutputCount; i++)
            weights[HeroLightingModel.OutputOffset + i * (hidden.Length + 1) + hidden.Length] = i == 0 ? 0.77f : 0.5f;

        for (int epoch = 0; epoch < TrainingEpochs; epoch++)
        {
            // Rotate the sample order each epoch while keeping the held-out sites separate.
            int shift = rng.Next(trainingCount);
            float rate = Mathf.Lerp(0.065f, 0.012f, epoch / (TrainingEpochs - 1f));
            for (int start = 0; start < trainingCount; start += BatchSize)
            {
                Array.Clear(gradients, 0, gradients.Length);
                int count = Mathf.Min(trainingCount - start, BatchSize);
                for (int j = 0; j < count; j++)
                    AccumulateLightGradient(samples[(shift + start + j) % trainingCount], weights, gradients, hidden, output, outputErrors);
                for (int j = 0; j < weights.Length; j++)
                {
                    velocity[j] = 0.74f * velocity[j] + gradients[j] / count;
                    weights[j] -= rate * velocity[j];
                }
            }

            float error = 0f, sky = 0f;
            for (int j = trainingCount; j < samples.Count; j++)
            {
                var sample = samples[j];
                HeroLightingModel.Forward(weights, sample.Inputs, hidden, output);
                for (int k = 0; k < output.Length; k++)
                {
                    float delta = Mathf.Abs(Mathf.Clamp01(output[k]) - sample.Target[k]);
                    error += delta;
                    if (k == 0) sky += delta;
                }
            }
            if (error >= bestError) continue;
            bestError = error;
            model.coefficients = (float[])weights.Clone();
            model.validationSkyError = sky / (samples.Count - trainingCount);
        }
        if (!model.Ready || model.validationSkyError > 0.10f)
            throw new InvalidOperationException($"Hero light validation failed ({model.validationSkyError:P1}).");
        Debug.Log($"ISLAND NEURAL HERO {trainingCount} training sites, {samples.Count - trainingCount} held out, "
            + $"sky mean absolute error {model.validationSkyError:P2}");
    }

    static void AccumulateLightGradient(LightSample sample, float[] weights, float[] gradient, float[] hidden,
        float[] output, float[] outputErrors)
    {
        HeroLightingModel.Forward(weights, sample.Inputs, hidden, output);
        for (int o = 0; o < output.Length; o++)
        {
            float error = output[o] - sample.Target[o];
            outputErrors[o] = error;
            int row = HeroLightingModel.OutputOffset + o * (hidden.Length + 1);
            for (int h = 0; h < hidden.Length; h++) gradient[row + h] += error * hidden[h];
            gradient[row + hidden.Length] += error;
        }
        for (int h = 0; h < hidden.Length; h++)
        {
            if (hidden[h] <= 0f) continue;
            float error = 0f;
            for (int o = 0; o < output.Length; o++)
                error += outputErrors[o] * weights[HeroLightingModel.OutputOffset + o * (hidden.Length + 1) + h];

            int row = h * (sample.Inputs.Length + 1);
            for (int i = 0; i < sample.Inputs.Length; i++) gradient[row + i] += error * sample.Inputs[i];
            gradient[row + sample.Inputs.Length] += error;
        }
    }
}
