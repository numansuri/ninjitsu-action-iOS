using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public static partial class NinjaBuilder
{
    const int SurfaceSize = 1024;
    const string CourtyardName = "Courtyard Details";
    static readonly Vector2[] CourtyardLanterns =
    {
        new Vector2(-5.4f, -12f), new Vector2(5.4f, -12f),
        new Vector2(-8.5f, 9f), new Vector2(8.5f, 9f)
    };

    [MenuItem("Ninja/Upgrade Courtyard")]
    public static void UpgradeCourtyard()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity")
            scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");

        var terrain = Terrain.activeTerrain;
        var village = GameObject.Find("Village");
        if (!terrain || !village) throw new InvalidOperationException("Main must contain the island terrain and Village.");
        EnhanceCourtyard(terrain, village.transform);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("COURTYARD UPGRADE COMPLETE");
    }

    static void EnhanceCourtyard(Terrain terrain, Transform village)
    {
        var cedar = Surface("DarkWood", "japanese_cedar_planks", new Color(0.53f, 0.42f, 0.34f));
        var wood = Surface("Wood", "hinoki_planks", new Color(0.93f, 0.89f, 0.82f));
        var roof = Surface("Roof", "grey_roof_tiles", new Color(0.62f, 0.65f, 0.69f));
        var stone = Surface("Stone", "japanese_stone_wall", new Color(0.86f, 0.86f, 0.80f));
        Surface("Plaster", "plaster_007", new Color(0.97f, 0.92f, 0.83f));
        var lacquer = Mat("Lacquer", cedar.GetTexture("_BaseMap") as Texture2D, cedar.GetTexture("_BumpMap") as Texture2D,
            new Color(0.72f, 0.19f, 0.12f), 0.44f);
        lacquer.SetFloat("_BumpScale", 0.32f);

        var rangerMap = PackSurface("RangerSurface", $"{TP}/Characters/Textures/T_Ranger_ORM.png", null, null);
        foreach (var name in new[] { "HeroOutfit", "NinjaOutfit", "ThrowerOutfit", "EliteOutfit" })
            SetSurfaceMap(AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/{name}.mat"), rangerMap);

        PaintCourtyard(terrain);
        TuneCourtyardLighting();
        var details = village.Find(CourtyardName);
        if (details) Object.DestroyImmediate(details.gameObject);

        var root = new GameObject(CourtyardName).transform;
        root.SetParent(village, false);
        var pagoda = village.Find("Pagoda");
        ShapePagodaRoofs(pagoda, root, roof, cedar);
        AddPagodaDoors(pagoda, root, wood, cedar);
        var paper = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/Paper.mat");
        foreach (var point in CourtyardLanterns) AddCourtyardLantern(root, GroundPoint(terrain, point), stone, paper);
        BakeLanternPools(root, terrain);
    }

    static Material Surface(string name, string folder, Color tint)
    {
        string directory = $"{TP}/Textures/{folder}";
        var normal = Tex(Find(directory, "_nor_gl"));
        var existing = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/{name}.mat");
        var tiling = existing ? existing.GetTextureScale("_BaseMap") : Vector2.one;
        var material = Mat(name, Tex(Find(directory, "_Diffuse")), normal, tint, 0.55f, tiling: tiling);
        material.SetTextureScale("_BumpMap", tiling);
        var map = SurfaceMap(name, directory);
        SetSurfaceMap(material, map);
        return material;
    }

    static Texture2D SurfaceMap(string name, string directory) =>
        PackSurface(name + "Surface", Find(directory, "_arm"), Find(directory, "_Rough"), Find(directory, "_AO"));

    static void SetSurfaceMap(Material material, Texture2D map)
    {
        material.SetTexture("_MetallicGlossMap", map);
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.SetTexture("_OcclusionMap", map);
        material.EnableKeyword("_OCCLUSIONMAP");
        material.SetFloat("_Smoothness", 0.87f);
        material.SetFloat("_OcclusionStrength", 0.68f);
        EditorUtility.SetDirty(material);
    }

    static Texture2D PackSurface(string name, string packed, string roughness, string occlusion)
    {
        var pixels = new Color32[SurfaceSize * SurfaceSize];
        if (packed != null)
        {
            var sources = ReadMap(packed);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(sources[i].b, sources[i].r, 128, (byte)(255 - sources[i].g));
        }
        else
        {
            var rough = ReadMap(roughness);
            var ao = ReadMap(occlusion);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(0, ao[i].r, 128, (byte)(255 - rough[i].r));
        }

        var texture = new Texture2D(SurfaceSize, SurfaceSize, TextureFormat.RGBA32, false, true);
        texture.SetPixels32(pixels);
        string path = $"{GEN}/{name}.png";
        var png = texture.EncodeToPNG();
        Object.DestroyImmediate(texture);
        if (!File.Exists(path) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(path), png))
        {
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var mobile = importer.GetPlatformTextureSettings("iPhone");
        if (importer.sRGBTexture || !mobile.overridden || mobile.format != TextureImporterFormat.ASTC_6x6)
        {
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.mipmapEnabled = true;
            mobile.overridden = true;
            mobile.maxTextureSize = SurfaceSize;
            mobile.format = TextureImporterFormat.ASTC_6x6;
            importer.SetPlatformTextureSettings(mobile);
            importer.SaveAndReimport();
        }
        return Tex(path);
    }

    static Color32[] ReadMap(string path)
    {
        if (path == null) throw new FileNotFoundException("A courtyard material is missing its roughness or occlusion map.");
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(path))) throw new IOException($"Could not decode {path}");
            var pixels = texture.GetPixels32();
            if (texture.width == SurfaceSize && texture.height == SurfaceSize) return pixels;

            var downsampled = new Color32[SurfaceSize * SurfaceSize];
            for (int y = 0; y < SurfaceSize; y++)
            for (int x = 0; x < SurfaceSize; x++)
            {
                int u = (x * texture.width + texture.width / 2) / SurfaceSize;
                int v = (y * texture.height + texture.height / 2) / SurfaceSize;
                downsampled[y * SurfaceSize + x] = pixels[v * texture.width + u];
            }
            return downsampled;
        }
        finally { Object.DestroyImmediate(texture); }
    }

    static void PaintCourtyard(Terrain terrain)
    {
        const string path = GEN + "/Layer_courtyard.terrainlayer";
        const string paving = TP + "/Textures/paving_stones_070";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (!layer)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }
        layer.diffuseTexture = Tex(Find(paving, "_Diffuse"));
        layer.normalMapTexture = Tex(Find(paving, "_nor_gl"));
        layer.maskMapTexture = SurfaceMap("CourtyardPaving", paving);
        layer.tileSize = Vector2.one * 1.15f;
        layer.normalScale = 0.65f;
        layer.maskMapRemapMax = new Vector4(1f, 1f, 1f, 0.68f);
        EditorUtility.SetDirty(layer);

        var data = terrain.terrainData;
        var layers = new List<TerrainLayer>(data.terrainLayers);
        int pavingLayer = layers.IndexOf(layer);
        if (pavingLayer < 0)
        {
            pavingLayer = layers.Count;
            layers.Add(layer);
            data.terrainLayers = layers.ToArray();
        }

        int width = data.alphamapWidth, height = data.alphamapHeight;
        var weights = data.GetAlphamaps(0, 0, width, height);
        Vector3 origin = terrain.transform.position, size = data.size;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float wx = origin.x + size.x * x / (width - 1);
            float wz = origin.z + size.z * y / (height - 1);
            float ellipse = new Vector2(wx / 13.5f, wz / 16f).magnitude;
            float irregularity = (Mathf.PerlinNoise(wx * 0.28f + 15f, wz * 0.28f + 15f) - 0.5f) * 0.19f;
            float courtyard = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 1.18f, ellipse + irregularity));
            float trailDistance = Mathf.Abs(wx - Mathf.Sin(wz * 0.025f) * 8f);
            float trail = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.9f, 3f, trailDistance + irregularity)))
                * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-40f, -30f, wz)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-13f, 0f, wz)));
            float coverage = 0.96f * Mathf.Max(courtyard, trail);
            float current = weights[y, x, pavingLayer];
            if (Mathf.Abs(coverage - current) < 0.0001f) continue;
            float scale = (1f - coverage) / Mathf.Max(0.001f, 1f - current);
            for (int m = 0; m < layers.Count; m++)
                weights[y, x, m] = m == pavingLayer ? coverage : weights[y, x, m] * scale;
        }

        data.SetAlphamaps(0, 0, weights);
        EditorUtility.SetDirty(data);
    }

    static void TuneCourtyardLighting()
    {
        var sun = RenderSettings.sun;
        sun.transform.rotation = Quaternion.Euler(32f, -42f, 0f);
        sun.color = new Color(1f, 0.89f, 0.76f);
        sun.intensity = 1.58f;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.66f, 0.81f);
        RenderSettings.ambientGroundColor = new Color(0.23f, 0.22f, 0.19f);

        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{GEN}/PostFX.asset");
        if (profile.TryGet(out ColorAdjustments color))
        {
            color.contrast.Override(9f);
            color.saturation.Override(4f);
            EditorUtility.SetDirty(color);
        }
        if (profile.TryGet(out Bloom bloom))
        {
            bloom.intensity.Override(0.40f);
            EditorUtility.SetDirty(bloom);
        }
        EditorUtility.SetDirty(profile);
    }

    static Vector3 GroundPoint(Terrain terrain, Vector2 point)
    {
        var position = new Vector3(point.x, 0f, point.y);
        position.y = terrain.SampleHeight(position) + terrain.transform.position.y;
        return position;
    }

    static void ShapePagodaRoofs(Transform pagoda, Transform parent, Material tiles, Material fascia)
    {
        foreach (var renderer in pagoda.GetComponentsInChildren<MeshRenderer>())
            if (renderer.sharedMaterial == tiles) renderer.enabled = false;

        const string path = GEN + "/PagodaRoofs.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = new Mesh { name = "Curved pagoda eaves" };
            AssetDatabase.CreateAsset(mesh, path);
        }
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var roofIndices = new List<int>();
        var trimIndices = new List<int>();
        float wall = 7f;
        for (int floor = 0; floor < 4; floor++, wall *= 0.8f)
        {
            float height = 3.5f + floor * 3.3f;
            bool topFloor = floor == 3;
            float inner = topFloor ? 0.22f : wall * 0.4f - 0.035f;
            float outer = wall * 0.5f + 1.6f;
            for (int side = 0; side < 4; side++)
            {
                AddRoofSide(side, height, inner, outer, vertices, uv, roofIndices, trimIndices);
                AddRoofTrim(side, height, wall * 0.5f, inner, outer, vertices, uv, trimIndices);
                if (topFloor) AddRoofCap(side, height, inner, vertices, uv, roofIndices);
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(roofIndices, 0);
        mesh.SetTriangles(trimIndices, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);

        var eaves = new GameObject("Curved pagoda eaves");
        eaves.transform.SetParent(parent, false);
        eaves.transform.SetPositionAndRotation(pagoda.position, pagoda.rotation);
        eaves.AddComponent<MeshFilter>().sharedMesh = mesh;
        eaves.AddComponent<MeshRenderer>().sharedMaterials = new[] { tiles, fascia };
    }

    static void AddRoofSide(int side, float height, float inner, float outer, List<Vector3> vertices,
        List<Vector2> uv, List<int> top, List<int> trim)
    {
        const int across = 12, slope = 5;
        const float thickness = 0.13f;
        int start = vertices.Count;
        for (int y = 0; y <= slope; y++)
        for (int x = 0; x <= across; x++)
        {
            float t = y / (float)slope;
            float width = 2f * x / across - 1f;
            float depth = Mathf.Lerp(inner, outer, t);
            Vector3 vertex = RoofPoint(side, width * depth, height + RoofLift(t, width), depth);
            Vector2 tileUV = new Vector2(width * depth * 0.55f, t * (outer - inner) * 0.55f);
            vertices.Add(vertex);
            vertices.Add(vertex - Vector3.up * thickness);
            uv.Add(tileUV);
            uv.Add(tileUV);
            if (x == across || y == slope) continue;
            int a = start + 2 * (y * (across + 1) + x);
            int b = a + 2, c = a + 2 * (across + 1), d = c + 2;
            top.AddRange(new[] { a, c, b, b, c, d });
            trim.AddRange(new[] { a + 1, b + 1, c + 1, b + 1, d + 1, c + 1 });
            if (y == slope - 1) trim.AddRange(new[] { c, c + 1, d, d, c + 1, d + 1 });
        }
    }

    static Vector3 RoofPoint(int side, float x, float y, float z) => side switch
    {
        1 => new Vector3(z, y, -x),
        2 => new Vector3(-x, y, -z),
        3 => new Vector3(-z, y, x),
        _ => new Vector3(x, y, z)
    };

    static float RoofLift(float t, float width) =>
        0.16f + 0.63f * Mathf.Pow(1f - t, 1.65f) + 0.26f * t * t * Mathf.Pow(Mathf.Abs(width), 3f);

    static void AddRoofTrim(int side, float height, float halfWall, float inner, float outer,
        List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
    {
        const int across = 12;
        float depth = halfWall + 0.02f;
        float t = Mathf.InverseLerp(inner, outer, depth);
        int start = vertices.Count;
        for (int x = 0; x <= across; x++)
        {
            float width = 2f * x / across - 1f;
            float lift = RoofLift(t, width);
            vertices.Add(RoofPoint(side, width * depth, height - 0.03f, depth));
            vertices.Add(RoofPoint(side, width * depth, height + lift - 0.105f, depth));
            uv.Add(new Vector2(width * depth, 0f));
            uv.Add(new Vector2(width * depth, lift));
            if (x == across) continue;
            int i = start + 2 * x;
            triangles.AddRange(new[] { i, i + 2, i + 1, i + 2, i + 3, i + 1 });
        }
    }

    static void AddRoofCap(int side, float height, float inner, List<Vector3> vertices, List<Vector2> uv, List<int> triangles)
    {
        int index = vertices.Count;
        float edge = height + RoofLift(0f, 0f);
        vertices.Add(RoofPoint(side, -inner, edge, inner));
        vertices.Add(RoofPoint(side, inner, edge, inner));
        vertices.Add(new Vector3(0f, edge + 0.16f, 0f));
        uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.one * 0.5f });
        triangles.AddRange(new[] { index, index + 1, index + 2 });
    }

    static void AddPagodaDoors(Transform pagoda, Transform parent, Material boards, Material cedar)
    {
        var door = new GameObject("Pagoda doors").transform;
        door.SetParent(parent, false);
        door.SetPositionAndRotation(pagoda.position, pagoda.rotation);
        LanternPart(door, cedar, new Vector3(0f, 2.02f, -3.525f), new Vector3(2.2f, 2.21f, 0.13f));
        for (int side = -1; side <= 1; side += 2)
        {
            LanternPart(door, boards, new Vector3(side * 0.51f, 2.02f, -3.62f), new Vector3(0.93f, 1.98f, 0.07f));
            LanternPart(door, cedar, new Vector3(side * 0.51f, 2.55f, -3.68f), new Vector3(0.93f, 0.09f, 0.06f));
            LanternPart(door, cedar, new Vector3(side * 0.51f, 1.50f, -3.68f), new Vector3(0.93f, 0.09f, 0.06f));
        }
    }

    static void AddCourtyardLantern(Transform parent, Vector3 position, Material stone, Material paper)
    {
        var lantern = new GameObject("Stone lantern").transform;
        lantern.SetParent(parent, false);
        lantern.position = position;
        LanternPart(lantern, stone, new Vector3(0, 0.1f, 0), new Vector3(0.65f, 0.26f, 0.65f));
        LanternPart(lantern, stone, new Vector3(0, 0.53f, 0), new Vector3(0.24f, 0.76f, 0.24f));
        LanternPart(lantern, stone, new Vector3(0, 0.94f, 0), new Vector3(0.54f, 0.13f, 0.54f));
        LanternPart(lantern, paper, new Vector3(0, 1.15f, 0), new Vector3(0.34f, 0.36f, 0.34f));
        LanternPart(lantern, stone, new Vector3(0, 1.39f, 0), new Vector3(0.67f, 0.15f, 0.67f));
        LanternPart(lantern, stone, new Vector3(0, 1.50f, 0), new Vector3(0.42f, 0.15f, 0.42f));
        for (int i = 0; i < 4; i++)
            LanternPart(lantern, stone, new Vector3(i % 2 == 0 ? -0.19f : 0.19f, 1.15f, i < 2 ? -0.19f : 0.19f),
                new Vector3(0.055f, 0.41f, 0.055f));
    }

    static void LanternPart(Transform parent, Material material, Vector3 center, Vector3 size)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = center;
        part.transform.localScale = size;
        part.isStatic = true;
        part.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(part.GetComponent<Collider>());
    }

    static void BakeLanternPools(Transform root, Terrain terrain)
    {
        const float radius = 2.7f;
        const int segments = 14;
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var indices = new List<int>();

        foreach (var pos in CourtyardLanterns)
        {
            int start = vertices.Count;
            for (int y = 0; y <= segments; y++)
            for (int x = 0; x <= segments; x++)
            {
                var offset = new Vector2(x, y) / segments * (radius * 2f) - Vector2.one * radius;
                Vector3 position = GroundPoint(terrain, pos + offset) + Vector3.up * 0.055f;
                vertices.Add(root.InverseTransformPoint(position));
                float falloff = Mathf.Pow(1f - Mathf.Clamp01(offset.magnitude / radius), 1.65f);
                colors.Add(new Color(1f, 0.44f, 0.15f, 0.39f * falloff));
                if (x == segments || y == segments) continue;
                int i = start + y * (segments + 1) + x;
                indices.Add(i); indices.Add(i + segments + 1); indices.Add(i + 1);
                indices.Add(i + 1); indices.Add(i + segments + 1); indices.Add(i + segments + 2);
            }
        }

        const string meshPath = GEN + "/CourtyardLanternPools.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (!mesh)
        {
            mesh = new Mesh { name = "Baked courtyard lantern light" };
            AssetDatabase.CreateAsset(mesh, meshPath);
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        EditorUtility.SetDirty(mesh);

        const string matPath = GEN + "/CourtyardLanternLight.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!material)
        {
            material = new Material(Shader.Find("NinjaWorld/Baked Lantern Light"));
            AssetDatabase.CreateAsset(material, matPath);
        }

        var pools = new GameObject("Baked lantern light");
        pools.transform.SetParent(root, false);
        pools.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = pools.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }
}
