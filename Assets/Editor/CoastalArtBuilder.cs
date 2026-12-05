using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class NinjaBuilder
{
    const string ForestSource = "Assets/Art/ForestLitterSource.png";
    const string TrailLayerPath = GEN + "/Layer_forest_litter.terrainlayer";
    const string LandmarkRoot = "Pagoda rafter detail";
    static readonly Vector2 TrailEntrance = new Vector2(-3f, -39f);
    static readonly Vector2 TrailEnd = new Vector2(-37f, -120f);
    static readonly Vector2[] LakeCenters = { new Vector2(-40, -130), new Vector2(95, -60), new Vector2(-110, 70) };

    [MenuItem("Ninja/Upgrade Forest Route")]
    public static void UpgradeForestRoute()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity")
            scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        var terrain = Terrain.activeTerrain;
        var village = GameObject.Find("Village");
        if (!terrain || !village) throw new InvalidOperationException("The main scene needs the island terrain and village.");
        var model = AssetDatabase.LoadAssetAtPath<HeroLightingModel>($"{GEN}/HeroLightingModel.asset");
        BuildCoastalArt(terrain, village.transform, model && model.Ready ? model : null);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("FOREST ROUTE UPGRADE COMPLETE");
    }

    static void BuildCoastalArt(Terrain terrain, Transform village, HeroLightingModel island)
    {
        PaintForestRoute(terrain, island);
        ConfigureWetShore();
        AddShoreStones(terrain, island != null);
        AddPagodaRafters(village);
        DetailHeroCloth();
        BakeWaterDepth(terrain);
        if (RenderSettings.sun) RenderSettings.sun.shadowStrength = 0.77f;
        RenderSettings.ambientEquatorColor = new Color(0.48f, 0.52f, 0.48f);
        RenderSettings.ambientGroundColor = new Color(0.29f, 0.30f, 0.26f);
    }

    static void PaintForestRoute(Terrain terrain, HeroLightingModel island)
    {
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(TrailLayerPath);
        if (!layer)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, TrailLayerPath);
        }
        BakeForestMaterial(layer);
        layer.tileSize = Vector2.one * 1.8f;
        layer.normalScale = 0.55f;
        layer.maskMapRemapMax = new Vector4(1, 1, 1, 0.68f);
        EditorUtility.SetDirty(layer);

        var data = terrain.terrainData;
        var layers = new List<TerrainLayer>(data.terrainLayers);
        var groundLayer = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{GEN}/Layer_forest.terrainlayer");
        int forestGround = layers.IndexOf(groundLayer);
        int forest = layers.IndexOf(layer);
        if (forest < 0)
        {
            forest = layers.Count;
            layers.Add(layer);
            data.terrainLayers = layers.ToArray();
        }

        int width = data.alphamapWidth, height = data.alphamapHeight;
        var blend = data.GetAlphamaps(0, 0, width, height);
        Vector3 origin = terrain.transform.position, size = data.size;
        float pathLength = TrailEntrance.y - TrailEnd.y;
        for (int y = 0; y < height; y++)
        {
            float wz = origin.z + size.z * y / (height - 1);
            float pathTime = (TrailEntrance.y - wz) / pathLength;
            if (!island && (pathTime <= 0f || pathTime >= 1.2f)) continue;
            float fade = SmoothRamp(0, 0.17f, pathTime) * (1f - SmoothRamp(0.87f, 1.2f, pathTime));
            float center = Mathf.Lerp(TrailEntrance.x, TrailEnd.x, pathTime) + Mathf.Sin(pathTime * Mathf.PI * 2f) * 4f;
            for (int x = 0; x < width; x++)
            {
                float wx = origin.x + size.x * x / (width - 1);
                float offset = Mathf.Abs(wx - center);
                if (!island && offset > 30f) continue;
                float fringe = Mathf.PerlinNoise(wx * 0.17f + 37f, wz * 0.17f + 48f);
                float valley = 1f - SmoothRamp(8f, 27f, offset + fringe * 4f);
                float soilTrail = (1f - SmoothRamp(1.25f, 2.7f, offset)) * 0.88f;
                float land = data.GetInterpolatedHeight(x / (width - 1f), y / (height - 1f)) + origin.y;
                float bank = SmoothRamp(World.WaterLevel - 0.18f, World.WaterLevel + 1.0f, land);
                float route = Mathf.Max(soilTrail, valley * Mathf.Lerp(0.3f, 0.84f, fringe)) * fade;
                float existingGround = forestGround >= 0 ? blend[y, x, forestGround] / Mathf.Max(0.001f, 1f - blend[y, x, forest]) : 0f;
                float beyondRoute = island ? IslandLitter(island, wx, wz, land, fringe, existingGround) : 0f;
                float weight = Mathf.Max(route, beyondRoute) * bank;
                if (Mathf.Abs(weight - blend[y, x, forest]) < 0.0001f) continue;

                float remaining = (1f - weight) / Mathf.Max(0.001f, 1f - blend[y, x, forest]);
                for (int m = 0; m < layers.Count; m++)
                    blend[y, x, m] = m == forest ? weight : blend[y, x, m] * remaining;
            }
        }
        data.SetAlphamaps(0, 0, blend);
        EditorUtility.SetDirty(data);
    }

    static float IslandLitter(HeroLightingModel island, float x, float z, float land, float patch, float existingForest)
    {
        float radius = new Vector2(x, z).magnitude;
        if (radius < 39f || land >= 31f) return 0f;
        float canopy = island.SampleCanopy(new Vector3(x, land, z));
        float woodland = Mathf.Max(canopy * 0.96f, existingForest * 0.61f);
        return woodland * Mathf.Lerp(0.43f, 0.92f, patch) * SmoothRamp(39f, 54f, radius)
            * SmoothRamp(2.1f, 5f, PathDist(x, z)) * (1f - SmoothRamp(19f, 31f, land));
    }

    static float SmoothRamp(float start, float end, float value) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));

    static void BakeForestMaterial(TerrainLayer layer)
    {
        int n = SurfaceSize;
        Color32[] color = ReadMap(ForestSource);
        FeatherOppositeEdges(color, n);

        var relief = new float[color.Length];
        for (int i = 0; i < color.Length; i++)
        {
            var c = color[i];
            relief[i] = (0.21f * c.r + 0.72f * c.g + 0.07f * c.b) / 255f;
        }
        var normals = new Color32[color.Length];
        var masks = new Color32[color.Length];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int i = y * n + x;
            float l = relief[y * n + (x + n - 1) % n];
            float r = relief[y * n + (x + 1) % n];
            float b = relief[((y + n - 1) % n) * n + x];
            float t = relief[((y + 1) % n) * n + x];
            normals[i] = EncodeNormal(new Vector3((l - r) * 1.18f, (b - t) * 1.18f, 1));
            float cavity = Mathf.Clamp01(0.89f + (relief[i] - (l + r + b + t) * 0.25f) * 0.72f);
            masks[i] = new Color32(0, Byte(cavity), Byte(relief[i]), Byte(0.10f + relief[i] * 0.34f));
        }
        layer.diffuseTexture = WriteRouteTexture("ForestLitterColor", n, color, colorSpace: true);
        layer.normalMapTexture = WriteRouteTexture("ForestLitterNormal", n, normals, normal: true);
        layer.maskMapTexture = WriteRouteTexture("ForestLitterMask", n, masks);
    }

    static void FeatherOppositeEdges(Color32[] pixels, int size)
    {
        const int strip = 24;
        for (int position = 0; position < size; position++)
        for (int delta = 0; delta < strip; delta++)
        {
            float blend = 0.5f * (1f - SmoothRamp(0, strip, delta));
            AverageEdges(pixels, position * size + delta, position * size + size - 1 - delta, blend);
        }
        for (int position = 0; position < size; position++)
        for (int delta = 0; delta < strip; delta++)
        {
            float blend = 0.5f * (1f - SmoothRamp(0, strip, delta));
            AverageEdges(pixels, delta * size + position, (size - 1 - delta) * size + position, blend);
        }
    }

    static void AverageEdges(Color32[] pixels, int a, int b, float blend)
    {
        var first = pixels[a];
        var second = pixels[b];
        pixels[a] = Color32.Lerp(first, second, blend);
        pixels[b] = Color32.Lerp(second, first, blend);
    }

    static void BakeWaterDepth(Terrain terrain)
    {
        const int n = 512;
        Vector3 origin = terrain.transform.position, size = terrain.terrainData.size;
        var pixels = new Color32[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
            float bottom = terrain.terrainData.GetInterpolatedHeight(u, v) + origin.y;
            float depth = (World.WaterLevel - bottom + 2f) / 8f;
            float breakup = 0.42f + 0.38f * Mathf.PerlinNoise(u * size.x * 0.75f + 17f, v * size.z * 0.75f + 91f);
            pixels[y * n + x] = new Color32(Byte(depth), Byte(breakup), 0, 255);
        }
        var depthMap = WriteRouteTexture("IslandWaterDepth", n, pixels, clamp: true);
        var water = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/Water.mat");
        if (!depthMap) throw new InvalidOperationException("Unity did not load the generated lake depth map.");
        if (!water.HasProperty("_LakeBedMap")) throw new InvalidOperationException("The water shader has no lake depth texture slot.");
        water.SetTexture("_LakeBedMap", depthMap);
        if (!water.GetTexture("_LakeBedMap")) throw new InvalidOperationException("Could not bind the lake depth map.");
        water.SetVector("_DepthBounds", new Vector4(origin.x, origin.z, size.x, size.z));
        water.SetColor("_ShallowColor", new Color(0.112f, 0.27f, 0.235f, 0.5f));
        water.SetColor("_DeepColor", new Color(0.034f, 0.14f, 0.16f, 0.93f));
        water.SetFloat("_Gloss", 190f);
        water.SetFloat("_WaveScale", 0.23f);
        EditorUtility.SetDirty(water);
        AssetDatabase.SaveAssetIfDirty(water);
    }

    static void ConfigureWetShore()
    {
        var mud = AssetDatabase.LoadAssetAtPath<TerrainLayer>($"{GEN}/Layer_mud.terrainlayer");
        mud.maskMapTexture = SurfaceMap("WetShore", $"{TP}/Textures/brown_mud_leaves_01");
        mud.diffuseRemapMax = new Vector4(0.79f, 0.85f, 0.83f, 1f);
        mud.maskMapRemapMin = new Vector4(0f, 0f, 0f, 0.16f);
        mud.maskMapRemapMax = new Vector4(0f, 1f, 1f, 0.79f);
        EditorUtility.SetDirty(mud);
    }

    static void AddShoreStones(Terrain terrain, bool islandWide)
    {
        const string name = "Lake shore stones";
        var previous = GameObject.Find(name);
        if (previous) Object.DestroyImmediate(previous);
        var rng = new System.Random(714);
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        var lakes = islandWide ? LakeCenters : new[] { LakeCenters[0] };
        foreach (var lake in lakes)
        {
            if (GroundPoint(terrain, lake).y >= World.WaterLevel) continue;
            ScatterShoreStones(terrain, lake, rng, vertices, uv, triangles);
        }

        const string path = GEN + "/LakeShoreStones.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = new Mesh { name = name };
            AssetDatabase.CreateAsset(mesh, path);
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        EditorUtility.SetDirty(mesh);

        var stones = new GameObject(name);
        stones.AddComponent<MeshFilter>().sharedMesh = mesh;
        stones.AddComponent<MeshRenderer>().sharedMaterial = TexMat("aerial_rocks_02", "WetPebbles",
            new Color(0.61f, 0.67f, 0.62f), 0.46f, Vector2.one);
        stones.isStatic = true;
    }

    static void ScatterShoreStones(Terrain terrain, Vector2 lake, System.Random rng, List<Vector3> vertices,
        List<Vector2> uv, List<int> triangles)
    {
        for (int i = 0; i < 54; i++)
        {
            float angle = (i + (float)rng.NextDouble()) * Mathf.PI * 2f / 54f;
            if (rng.NextDouble() < 0.22f + 0.17f * Mathf.Sin(angle * 5f)) continue;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            for (float distance = 3f; distance < 31f; distance += 0.35f)
            {
                var shore = GroundPoint(terrain, lake + direction * distance);
                if (shore.y < World.WaterLevel + 0.08f) continue;
                if (distance > 3f && shore.y < World.WaterLevel + 0.55f)
                {
                    var offset = GroundPoint(terrain, lake + direction * (distance + 0.36f * (float)rng.NextDouble()));
                    AddStone(offset, 0.13f + 0.27f * (float)rng.NextDouble(), rng, vertices, uv, triangles);
                }
                break;
            }
        }
    }

    static void AddStone(Vector3 center, float size, System.Random rng, List<Vector3> vertices,
        List<Vector2> uv, List<int> triangles)
    {
        const int sides = 7;
        int index = vertices.Count;
        float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
        for (int ring = 0; ring < 3; ring++)
        for (int side = 0; side < sides; side++)
        {
            float phase = angle + side * Mathf.PI * 2f / sides;
            float radius = size * (0.82f + 0.32f * (float)rng.NextDouble());
            float spread = ring == 0 ? 0.67f : ring == 1 ? 1f : 0.48f;
            float y = ring == 0 ? -0.16f : ring == 1 ? 0.19f : 0.62f;
            var point = center + new Vector3(Mathf.Cos(phase) * radius * spread, y * size, Mathf.Sin(phase) * radius * spread);
            vertices.Add(point);
            uv.Add(new Vector2(point.x * 0.65f + ring * 0.026f, point.z * 0.65f + y * size));
            if (ring == 2) continue;
            int a = index + ring * sides + side, b = index + ring * sides + (side + 1) % sides;
            triangles.AddRange(new[] { a, a + sides, b, b, a + sides, b + sides });
        }
        int top = index + 2 * sides;
        for (int i = 1; i < sides - 1; i++) triangles.AddRange(new[] { top, top + i + 1, top + i });
    }

    static void DetailHeroCloth()
    {
        const int weaveSize = 128;
        var weave = new Color32[weaveSize * weaveSize];
        for (int y = 0; y < weaveSize; y++)
        for (int x = 0; x < weaveSize; x++)
        {
            float u = x * Mathf.PI * 2f / weaveSize, v = y * Mathf.PI * 2f / weaveSize;
            float dx = Mathf.Cos(10f * u) * (0.12f + 0.055f * Mathf.Cos(5f * (u + v)));
            float dy = Mathf.Cos(10f * v) * (0.10f - 0.044f * Mathf.Cos(5f * (u + v)));
            weave[y * weaveSize + x] = EncodeNormal(new Vector3(dx, dy, 1));
        }

        const int maskSize = 512;
        var orm = ReadMap($"{TP}/Characters/Textures/T_Ranger_ORM.png");
        var mask = new Color32[maskSize * maskSize];
        for (int y = 0; y < maskSize; y++)
        for (int x = 0; x < maskSize; x++)
        {
            var data = orm[(y * SurfaceSize / maskSize) * SurfaceSize + x * SurfaceSize / maskSize];
            float dielectric = 1 - SmoothRamp(0.04f, 0.42f, data.b / 255f);
            float rough = SmoothRamp(0.28f, 0.72f, data.g / 255f);
            mask[y * maskSize + x] = new Color32(0, 0, 0, Byte(dielectric * rough));
        }
        var hero = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/HeroOutfit.mat");
        hero.SetTexture("_DetailNormalMap", WriteRouteTexture("HeroClothWeave", weaveSize, weave, normal: true));
        hero.SetTexture("_DetailMask", WriteRouteTexture("HeroClothMask", maskSize, mask));
        hero.SetTextureScale("_DetailAlbedoMap", Vector2.one * 7f);
        hero.SetFloat("_DetailNormalMapScale", 0.8f);
        hero.EnableKeyword("_DETAIL_MULX2");
        EditorUtility.SetDirty(hero);
    }

    static Color32 EncodeNormal(Vector3 normal)
    {
        normal.Normalize();
        return new Color32(Byte(normal.x * 0.5f + 0.5f), Byte(normal.y * 0.5f + 0.5f), Byte(normal.z * 0.5f + 0.5f), 255);
    }

    static byte Byte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

    static Texture2D WriteRouteTexture(string name, int size, Color32[] colors, bool colorSpace = false,
        bool normal = false, bool clamp = false)
    {
        string path = $"{GEN}/{name}.png";
        var image = new Texture2D(size, size, TextureFormat.RGBA32, false, !colorSpace);
        image.SetPixels32(colors);
        byte[] bytes = image.EncodeToPNG();
        Object.DestroyImmediate(image);
        if (!File.Exists(path) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(path), bytes))
        {
            File.WriteAllBytes(path, bytes);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        var wrap = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        var mobile = importer.GetPlatformTextureSettings("iPhone");
        var format = clamp ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
        if (importer.sRGBTexture != colorSpace || importer.textureType != type || importer.wrapMode != wrap ||
            importer.mipmapEnabled == clamp || mobile.format != format || !mobile.overridden)
        {
            importer.textureType = type;
            importer.sRGBTexture = colorSpace;
            importer.wrapMode = wrap;
            importer.mipmapEnabled = !clamp;
            mobile.overridden = true;
            mobile.maxTextureSize = size;
            mobile.format = format;
            importer.SetPlatformTextureSettings(mobile);
            importer.SaveAndReimport();
        }
        return Tex(path);
    }

    static void AddPagodaRafters(Transform village)
    {
        var pagoda = village.Find("Pagoda");
        var previous = pagoda.Find(LandmarkRoot);
        if (previous) Object.DestroyImmediate(previous.gameObject);
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(cube);
        var rafters = new List<CombineInstance>();

        float width = 7f;
        for (int floor = 0; floor < 4; floor++, width *= 0.8f)
        for (int side = 0; side < 4; side++)
        {
            var rotation = Quaternion.Euler(0, side * 90f, 0);
            int count = Mathf.RoundToInt(width / 0.61f);
            for (int i = -count; i <= count; i++)
            {
                var location = rotation * new Vector3(i * 0.37f, 3.5f + floor * 3.3f + 0.11f, width * 0.5f + 0.69f);
                rafters.Add(new CombineInstance
                {
                    mesh = cubeMesh,
                    transform = Matrix4x4.TRS(location, rotation * Quaternion.Euler(9f, 0, 0),
                        new Vector3(0.11f, 0.13f, 1.22f))
                });
            }
        }
        const string path = GEN + "/PagodaRafters.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!mesh)
        {
            mesh = new Mesh { name = "Pagoda rafter detail" };
            AssetDatabase.CreateAsset(mesh, path);
        }
        mesh.Clear();
        mesh.CombineMeshes(rafters.ToArray(), true, true);
        EditorUtility.SetDirty(mesh);
        var trim = new GameObject(LandmarkRoot);
        trim.transform.SetParent(pagoda, false);
        trim.AddComponent<MeshFilter>().sharedMesh = mesh;
        trim.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{GEN}/DarkWood.mat");
        trim.isStatic = true;
    }
}
