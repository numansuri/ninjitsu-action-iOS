using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static partial class NinjaBuilder
{
    const string TP = "Assets/ThirdParty";
    const string GEN = "Assets/Generated";
    const float Size = 500f, Height = 70f;
    static System.Random rng;
    static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");

    [MenuItem("Ninja/Build Scene")]
    public static void BuildAll()
    {
        rng = new System.Random(7);
        Directory.CreateDirectory(GEN);
        SetupLayers();
        SetupRendering();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var terrain = BuildTerrain();
        BuildWater();
        var village = BuildVillage(terrain);
        ScatterRocks(terrain);
        BuildLighting();
        var controller = BuildAnimator();
        var gm = BuildGameplay(terrain, controller);
        EnhanceCourtyard(terrain, village.transform);
        BuildIslandArt(terrain, village.transform, gm.player);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Main.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Main.unity", true) };
        SetupPlayer();
        AssetDatabase.SaveAssets();
        Debug.Log("NINJA BUILD OK");
    }

    public static void BuildIOSSimulator() { BuildAll(); BuildIOS(true); }
    public static void BuildIOSDevice() { BuildAll(); BuildIOS(false); }
    public static void SimOnly() { BuildIOS(true); }
    public static void DeviceOnly() { BuildIOS(false); }

    static void BuildIOS(bool sim)
    {
        PlayerSettings.iOS.sdkVersion = sim ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
        EditorUserBuildSettings.development = false;
        PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
        EditorUserBuildSettings.development = false; EditorUserBuildSettings.allowDebugging = false; EditorUserBuildSettings.connectProfiler = false;
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/Scenes/Main.unity" }, locationPathName = sim ? "Builds/iOS-Sim" : "Builds/iOS", target = BuildTarget.iOS, options = BuildOptions.None });
        Debug.Log("NINJA IOS BUILD " + r.summary.result + " errors=" + r.summary.totalErrors);
        if (r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    // ---------- settings ----------
    static void SetupLayers()
    {
        var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tm.FindProperty("layers");
        layers.GetArrayElementAtIndex(World.CharacterLayer).stringValue = "Character";
        tm.ApplyModifiedProperties();
    }

    static void SetupRendering()
    {
        var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        rp.shadowDistance = 70f; rp.shadowCascadeCount = 2; rp.msaaSampleCount = 1; rp.supportsHDR = true; rp.renderScale = 1f;
        rp.maxAdditionalLightsCount = 4;
        var so = new SerializedObject(rp);
        foreach (var n in new[] { "m_MainLightShadowmapResolution" }) { var p = so.FindProperty(n); if (p != null) p.intValue = 2048; }
        var soft = so.FindProperty("m_SoftShadowsSupported"); if (soft != null) soft.boolValue = true;
        so.ApplyModifiedProperties();
        GraphicsSettings.defaultRenderPipeline = rp;
        for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = rp; }
        EditorUtility.SetDirty(rp);
    }

    static void SetupPlayer()
    {
        PlayerSettings.companyName = "Numan Suri";
        PlayerSettings.productName = "Ninja World";
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.numansuri.ninjaworld");
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false; PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true; PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, true);
        PlayerSettings.statusBarHidden = true;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Icon/icon.png");
        if (icon) PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
    }

    // ---------- materials ----------
    static Texture2D Tex(string path) => path == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    static string Find(string dir, string contains)
    {
        if (!Directory.Exists(dir)) return null;
        return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".meta") && Path.GetFileName(f).ToLower().Contains(contains.ToLower())).Select(f => f.Replace('\\', '/')).FirstOrDefault();
    }

    static Material Mat(string name, Texture2D albedo, Texture2D normal, Color color, float smooth, float metal = 0, bool cutout = false, Vector2? tiling = null)
    {
        string path = $"{GEN}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Lit); AssetDatabase.CreateAsset(m, path); }
        m.shader = Lit;
        m.SetTexture("_BaseMap", albedo); m.SetColor("_BaseColor", color);
        if (normal) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale", 1f); }
        m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        if (cutout) { m.SetFloat("_AlphaClip", 1); m.SetFloat("_Cutoff", 0.45f); m.EnableKeyword("_ALPHATEST_ON"); m.SetFloat("_Cull", 0); m.doubleSidedGI = true; }
        if (tiling.HasValue) m.SetTextureScale("_BaseMap", tiling.Value);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material TexMat(string folder, string name, Color tint, float smooth, Vector2 tiling)
    {
        string d = $"{TP}/Textures/{folder}";
        return Mat(name, Tex(Find(d, "_Diffuse")), Tex(Find(d, "_nor_gl")), tint, smooth, 0, false, tiling);
    }

    // ---------- terrain ----------
    public static float HeightAt(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float n = Mathf.PerlinNoise(x * 0.008f + 100, z * 0.008f + 50) * 0.6f + Mathf.PerlinNoise(x * 0.025f + 10, z * 0.025f + 20) * 0.3f + Mathf.PerlinNoise(x * 0.08f, z * 0.08f) * 0.06f;
        float h = 4f + n * 14f;
        float flat = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(45, 85, r));
        h = Mathf.Lerp(6.0f + Mathf.PerlinNoise(x * 0.05f, z * 0.05f) * 0.6f, h, flat);
        float mount = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(170, 245, r));
        h += mount * (25f + Mathf.PerlinNoise(x * 0.015f + 7, z * 0.015f + 3) * 35f);
        // lakes
        h -= Lake(x, z, 95, -60, 32) * 7f + Lake(x, z, -110, 70, 26) * 6f + Lake(x, z, -40, -130, 22) * 6f;
        return h;
    }
    static float Lake(float x, float z, float cx, float cz, float rad) { float d = Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz)) / rad; return Mathf.Clamp01(1 - d * d) * Mathf.Clamp01(1 - d * d) * 1.6f; }
    public static float PathDist(float x, float z)
    {
        float d = Mathf.Abs(z - Mathf.Sin(x * 0.03f) * 6f); // east-west road
        d = Mathf.Min(d, Mathf.Abs(x - Mathf.Sin(z * 0.025f) * 8f)); // north-south road
        float r = Mathf.Sqrt(x * x + z * z); d = Mathf.Min(d, Mathf.Abs(r - 34f));
        return d;
    }

    static Terrain BuildTerrain()
    {
        var td = new TerrainData { heightmapResolution = 513, alphamapResolution = 512 };
        td.size = new Vector3(Size, Height, Size);
        int res = td.heightmapResolution;
        var h = new float[res, res];
        for (int y = 0; y < res; y++) for (int x = 0; x < res; x++)
        {
            float wx = x / (float)(res - 1) * Size - Size / 2, wz = y / (float)(res - 1) * Size - Size / 2;
            float v = HeightAt(wx, wz);
            if (PathDist(wx, wz) < 3f && Mathf.Sqrt(wx * wx + wz * wz) < 160) v -= 0.08f;
            h[y, x] = Mathf.Clamp01(v / Height);
        }
        td.SetHeights(0, 0, h);

        var layers = new[]
        {
            Layer("grass", "leafy_grass", 6, new Color(0.72f, 0.95f, 0.55f)), Layer("forest", "forest_ground_04", 5, new Color(0.85f, 0.95f, 0.75f)), Layer("rock", "aerial_rocks_02", 18, new Color(0.75f, 0.75f, 0.78f)),
            Layer("path", "gravel_road", 4), Layer("mud", "brown_mud_leaves_01", 5)
        };
        td.terrainLayers = layers;
        int ar = td.alphamapResolution; var a = new float[ar, ar, layers.Length];
        for (int y = 0; y < ar; y++) for (int x = 0; x < ar; x++)
        {
            float nx = x / (float)(ar - 1), nz = y / (float)(ar - 1);
            float wx = nx * Size - Size / 2, wz = nz * Size - Size / 2;
            float steep = td.GetSteepness(nx, nz), ht = td.GetInterpolatedHeight(nx, nz);
            float noise = Mathf.PerlinNoise(wx * 0.05f, wz * 0.05f);
            float rock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(17, 30, steep)) + Mathf.SmoothStep(0, 1, Mathf.InverseLerp(26, 45, ht)) * 0.8f;
            float path = Mathf.Sqrt(wx * wx + wz * wz) < 160 ? Mathf.Clamp01(1 - PathDist(wx, wz) / 3f) : 0;
            float mud = Mathf.Clamp01(1 - (ht - World.WaterLevel) / 1.2f);
            float forest = Mathf.Clamp01(noise * 1.6f - 0.6f);
            float grass = 1;
            float[] w = { grass, forest, rock, path * 1.5f, mud * 2 };
            w[0] *= (1 - forest) ; w[0] = Mathf.Max(0, w[0] - rock - path - mud); w[1] = Mathf.Max(0, w[1] - rock - path - mud);
            float sum = w.Sum(); if (sum < 0.001f) { w[0] = 1; sum = 1; }
            for (int i = 0; i < w.Length; i++) a[y, x, i] = w[i] / sum;
        }
        td.SetAlphamaps(0, 0, a);

        // trees
        var protos = new List<TreePrototype>();
        foreach (var n in new[] { "island_tree_01", "island_tree_02", "island_tree_03", "dead_tree_trunk" })
        {
            var pf = TreePrefab(n); if (pf) protos.Add(new TreePrototype { prefab = pf });
        }
        td.treePrototypes = protos.ToArray();
        var trees = new List<TreeInstance>();
        for (int i = 0; i < 20000 && trees.Count < 1100; i++)
        {
            float nx = (float)rng.NextDouble(), nz = (float)rng.NextDouble();
            float wx = nx * Size - Size / 2, wz = nz * Size - Size / 2;
            float r = Mathf.Sqrt(wx * wx + wz * wz);
            float ht = td.GetInterpolatedHeight(nx, nz);
            if (r < 55 || r > 225 || ht < World.WaterLevel + 1f || td.GetSteepness(nx, nz) > 28 || PathDist(wx, wz) < 6) continue;
            float dens = Mathf.PerlinNoise(wx * 0.02f + 3, wz * 0.02f + 9);
            if (rng.NextDouble() > dens * dens * 2.2f) continue;
            int p = rng.Next(protos.Count); if (p == protos.Count - 1 && rng.NextDouble() > 0.3) p = rng.Next(protos.Count - 1);
            float s = (p == protos.Count - 1 ? 1.5f : 2.4f) + (float)rng.NextDouble() * 1.2f;
            trees.Add(new TreeInstance { position = new Vector3(nx, ht / Height, nz), prototypeIndex = p, widthScale = s, heightScale = s, rotation = (float)(rng.NextDouble() * Mathf.PI * 2), color = Color.white, lightmapColor = Color.white });
        }
        td.SetTreeInstances(trees.ToArray(), true);

        // grass details
        var details = new List<DetailPrototype>();
        foreach (var gp in DetailPrefabs("grass_medium_01", 3))
            details.Add(new DetailPrototype { prototype = gp, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true, minWidth = 1.2f, maxWidth = 2.0f, minHeight = 1.2f, maxHeight = 2.2f, healthyColor = Color.white, dryColor = new Color(0.9f, 0.85f, 0.7f), noiseSpread = 0.3f, density = 1f });
        int grassCount = details.Count;
        foreach (var fp in DetailPrefabs("fern_02", 1))
            details.Add(new DetailPrototype { prototype = fp, usePrototypeMesh = true, renderMode = DetailRenderMode.VertexLit, useInstancing = true, minWidth = 1.0f, maxWidth = 1.6f, minHeight = 1.0f, maxHeight = 1.6f, healthyColor = Color.white, dryColor = Color.white, density = 1f });
        td.detailPrototypes = details.ToArray();
        td.SetDetailResolution(512, 32);
        for (int d = 0; d < details.Count; d++)
        {
            var map = new int[512, 512];
            for (int y = 0; y < 512; y++) for (int x = 0; x < 512; x++)
            {
                int ax = x * ar / 512, ay = y * ar / 512;
                float g = a[ay, ax, 0] + a[ay, ax, 1] * 0.5f;
                float wx = x / 511f * Size - Size / 2, wz = y / 511f * Size - Size / 2;
                float nz = Mathf.PerlinNoise(wx * 0.07f + d * 30, wz * 0.07f);
                map[y, x] = d < grassCount ? (g > 0.5f && nz > 0.3f ? (nz > 0.55f ? 4 : 2) : 0) : (a[ay, ax, 1] > 0.4f && nz > 0.55f ? 1 : 0);
            }
            td.SetDetailLayer(0, 0, d, map);
        }
        td.wavingGrassStrength = 0.3f; td.wavingGrassAmount = 0.3f;
        AssetDatabase.CreateAsset(td, $"{GEN}/Terrain.asset");

        var go = Terrain.CreateTerrainGameObject(td);
        go.name = "Terrain";
        go.transform.position = new Vector3(-Size / 2, 0, -Size / 2);
        var t = go.GetComponent<Terrain>();
        t.materialTemplate = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
        AssetDatabase.CreateAsset(t.materialTemplate, $"{GEN}/TerrainMat.mat");
        t.treeDistance = 160; t.treeBillboardDistance = 400; t.detailObjectDistance = 45; t.detailObjectDensity = 1f; t.heightmapPixelError = 4; t.basemapDistance = 120;
        t.drawInstanced = true;
        go.isStatic = true;
        return t;
    }

    static TerrainLayer Layer(string name, string folder, float tile, Color? tint = null)
    {
        string d = $"{TP}/Textures/{folder}";
        var l = new TerrainLayer { diffuseTexture = Tex(Find(d, "_Diffuse")), normalMapTexture = Tex(Find(d, "_nor_gl")), maskMapTexture = MaskTex(), tileSize = new Vector2(tile, tile), smoothness = 0.0f, metallic = 0f, normalScale = 1f };
        if (tint.HasValue) l.diffuseRemapMax = new Vector4(tint.Value.r, tint.Value.g, tint.Value.b, 1);
        AssetDatabase.DeleteAsset($"{GEN}/Layer_{name}.terrainlayer");
        AssetDatabase.CreateAsset(l, $"{GEN}/Layer_{name}.terrainlayer");
        return l;
    }

    static GameObject Bake(GameObject root, string name)
    {
        var combines = new List<CombineInstance>(); var mats = new List<Material>();
        var inv = Matrix4x4.Translate(-root.transform.position);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            var mr = mf.GetComponent<MeshRenderer>(); if (!mf.sharedMesh || !mr) continue;
            for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
            {
                var m = mr.sharedMaterials[Mathf.Min(i, mr.sharedMaterials.Length - 1)];
                int idx = mats.IndexOf(m);
                combines.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = i, transform = inv * mf.transform.localToWorldMatrix });
                mats.Add(m);
            }
        }
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.CombineMeshes(combines.ToArray(), false, true); mesh.RecalculateBounds();
        string mp = $"{GEN}/{name}_mesh.asset"; AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(mesh, mp);
        var go = new GameObject(name); go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats.ToArray();
        return go;
    }

    static Texture2D MaskTex()
    {
        string path = $"{GEN}/TerrainMask.png";
        if (!File.Exists(path))
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var c = new Color(0f, 1f, 0.5f, 0.06f); for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) t.SetPixel(x, y, c);
            File.WriteAllBytes(path, t.EncodeToPNG()); AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path); ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.SaveAndReimport();
        }
        return Tex(path);
    }

    static List<GameObject> DetailPrefabs(string name, int max)
    {
        var src = NaturePrefab(name, true); var list = new List<GameObject>(); if (!src) return list;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(src); PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var parts = inst.GetComponentsInChildren<MeshRenderer>().Select(r => r.gameObject).ToList();
        for (int i = 0; i < parts.Count && list.Count < max; i += Mathf.Max(1, parts.Count / max))
        {
            var g = Object.Instantiate(parts[i]); g.transform.position = Vector3.zero; g.transform.rotation = parts[i].transform.rotation; g.transform.localScale = parts[i].transform.lossyScale;
            var holder = new GameObject(name + "_" + i); g.transform.SetParent(holder.transform, true);
            var b = Bounds(holder); g.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            var baked = Bake(holder, $"{name}_{i}"); baked.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            list.Add(PrefabUtility.SaveAsPrefabAsset(baked, $"{GEN}/{name}_{i}.prefab")); Object.DestroyImmediate(holder); Object.DestroyImmediate(baked);
        }
        Object.DestroyImmediate(inst); return list;
    }

    static GameObject NaturePrefab(string name, bool detail = false)
    {
        string dir = $"{TP}/Nature/{name}";
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{dir}/{name}.fbx");
        if (!fbx) { Debug.LogWarning("missing " + name); return null; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
        {
            var mats = r.sharedMaterials.Length == 0 ? new Material[1] : new Material[r.sharedMaterials.Length];
            var mf = r.GetComponent<MeshFilter>();
            int sub = mf && mf.sharedMesh ? mf.sharedMesh.subMeshCount : 1;
            mats = new Material[sub];
            string rn = r.name.ToLower();
            for (int i = 0; i < sub; i++) mats[i] = NatureMat(name, rn, i, sub);
            r.sharedMaterials = mats;
            r.shadowCastingMode = detail ? ShadowCastingMode.Off : ShadowCastingMode.On;
        }
        string path = $"{GEN}/{name}.prefab";
        var pf = PrefabUtility.SaveAsPrefabAsset(inst, path);
        Object.DestroyImmediate(inst);
        return pf;
    }

    static Material NatureMat(string name, string part, int sub, int subCount)
    {
        string dir = $"{TP}/Nature/{name}/textures";
        var files = Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToList();
        string key = "";
        if (subCount > 1 || part.Contains("leaves") || part.Contains("branch") || part.Contains("twig") || part.Contains("trunk") || part.Contains("bark"))
        {
            var groups = files.Where(f => f.Contains("_diff_")).Select(f => Path.GetFileNameWithoutExtension(f)).OrderBy(s => s).ToList();
            if (part.Contains("lea") || part.Contains("twig") || part.Contains("foli")) key = groups.FirstOrDefault(g => g.Contains("lea") || g.Contains("twig")) ?? "";
            else if (part.Contains("branch")) key = groups.FirstOrDefault(g => g.Contains("branch")) ?? "";
            else if (subCount > 1 && sub < groups.Count) key = groups[sub];
        }
        string diff = files.FirstOrDefault(f => key != "" ? Path.GetFileNameWithoutExtension(f) == key : f.Contains("_diff_"));
        if (diff == null) diff = files.FirstOrDefault(f => f.Contains("_diff_"));
        string stem = Path.GetFileNameWithoutExtension(diff).Replace("_diff_1k", "");
        string nor = files.FirstOrDefault(f => Path.GetFileName(f).StartsWith(stem + "_nor_gl"));
        string alpha = files.FirstOrDefault(f => Path.GetFileName(f).StartsWith(stem + "_alpha"));
        bool cut = alpha != null;
        var albedo = Tex(diff);
        if (cut) albedo = MergeAlpha(albedo, Tex(alpha), $"{GEN}/{stem}_rgba.png");
        return Mat($"N_{stem}", albedo, nor != null && !nor.EndsWith(".exr") ? Tex(nor) : null, Color.white, cut ? 0.15f : 0.2f, 0, cut);
    }

    static Texture2D MergeAlpha(Texture2D rgb, Texture2D alpha, string path)
    {
        if (!File.Exists(path))
        {
            var rt = RenderTexture.GetTemporary(rgb.width, rgb.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rgb, rt); var c = ReadRT(rt, rgb.width, rgb.height);
            var rt2 = RenderTexture.GetTemporary(rgb.width, rgb.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(alpha, rt2); var al = ReadRT(rt2, rgb.width, rgb.height);
            RenderTexture.ReleaseTemporary(rt); RenderTexture.ReleaseTemporary(rt2);
            var px = c.GetPixels(); var ap = al.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i].a = ap[i].r;
            c.SetPixels(px); c.Apply();
            File.WriteAllBytes(path, c.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path); ti.alphaIsTransparency = true; ti.maxTextureSize = 1024; ti.SaveAndReimport();
        }
        return Tex(path);
    }
    static Texture2D ReadRT(RenderTexture rt, int w, int h) { var prev = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = prev; return t; }

    static GameObject TreePrefab(string name)
    {
        var pf = NaturePrefab(name); if (!pf) return null;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(pf);
        var full = Bake(inst, name + "_tree"); Object.DestroyImmediate(inst);
        var baked = MakeLodTree(full, name); Object.DestroyImmediate(full);
        var b = Bounds(baked);
        Debug.Log($"DIAG tree {name} baked bounds center={b.center} size={b.size}");
        var cap = baked.AddComponent<CapsuleCollider>(); cap.radius = 0.25f; cap.height = b.size.y; cap.center = new Vector3(0, b.size.y / 2, 0);
        var res = PrefabUtility.SaveAsPrefabAsset(baked, $"{GEN}/{name}_tree.prefab"); Object.DestroyImmediate(baked);
        return res;
    }

    struct Card { public Vector3 c; public Vector3[] p; public Vector2[] uv; public Vector3 n; public Vector4 t; }

    // Scanned trees have tens of thousands of tiny leaf/twig pieces that mesh simplification erases.
    // Replace each piece with one alpha-cut quad fitted in UV space, keep a random subset per LOD,
    // and enlarge kept pieces so canopy coverage stays similar. Trunks use Unity's mesh LOD simplifier.
    static GameObject MakeLodTree(GameObject full, string name)
    {
        var src = full.GetComponent<MeshFilter>().sharedMesh; var mats = full.GetComponent<MeshRenderer>().sharedMaterials;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
        src.GetVertices(verts); src.GetNormals(norms); src.GetUVs(0, uvs);
        var parent = new int[verts.Count]; for (int i = 0; i < parent.Length; i++) parent[i] = i;
        var rng = new System.Random(7);
        var cards = new Dictionary<int, List<Card>>();
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tri = src.GetTriangles(s);
            for (int t = 0; t < tri.Length; t += 3) { int a = UfFind(parent, tri[t]); parent[UfFind(parent, tri[t + 1])] = a; parent[UfFind(parent, tri[t + 2])] = a; }
            var comps = new Dictionary<int, HashSet<int>>();
            foreach (int v in tri) { int c = UfFind(parent, v); if (!comps.TryGetValue(c, out var l)) comps[c] = l = new HashSet<int>(); l.Add(v); }
            if (comps.Count < 1000) continue;
            var list = new List<Card>();
            foreach (var vs in comps.Values) { var cd = FitCard(vs, verts, norms, uvs); if (cd.HasValue) list.Add(cd.Value); }
            for (int i = list.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
            cards[s] = list;
            Debug.Log($"DIAG cards sub{s} comps={comps.Count} cards={list.Count}");
        }
        var keep = Enumerable.Range(0, src.subMeshCount).Where(i => !cards.ContainsKey(i)).ToList();
        var work = new Mesh { indexFormat = IndexFormat.UInt32 };
        var tans = new List<Vector4>(); src.GetTangents(tans);
        work.SetVertices(verts); if (norms.Count > 0) work.SetNormals(norms); if (tans.Count > 0) work.SetTangents(tans); if (uvs.Count > 0) work.SetUVs(0, uvs);
        work.subMeshCount = keep.Count; for (int i = 0; i < keep.Count; i++) work.SetTriangles(src.GetTriangles(keep[i]), i, true);
        MeshLodUtility.GenerateMeshLods(work, 10);
        int[] trunkTargets = { 12000, 4000, 1200 }; int[] leafCounts = { 6000, 2000, 600 }; int[] twigCounts = { 2200, 700, 200 };
        float[] heights = { 0.3f, 0.08f, 0.012f };
        var root = new GameObject(name + "_tree"); var lods = new List<LOD>(); int level = 0;
        for (int k = 0; k < 3; k++)
        {
            while (level < work.lodCount - 1 && TriCount(work, level) > trunkTargets[k]) level++;
            var m = ExtractLod(work, level);
            var mv = new List<Vector3>(); var mn = new List<Vector3>(); var mt = new List<Vector4>(); var mu = new List<Vector2>();
            m.GetVertices(mv); m.GetNormals(mn); m.GetTangents(mt); m.GetUVs(0, mu);
            if (mt.Count != mv.Count) { mt.Clear(); for (int i = 0; i < mv.Count; i++) mt.Add(new Vector4(1, 0, 0, 1)); }
            var subs = new List<List<int>>(); for (int s = 0; s < src.subMeshCount; s++) subs.Add(keep.Contains(s) ? new List<int>(m.GetTriangles(keep.IndexOf(s))) : new List<int>());
            int total = 0;
            foreach (var kv in cards)
            {
                var list = kv.Value; bool twig = list.Count < 15000;
                int n = Mathf.Min(list.Count, twig ? twigCounts[k] : leafCounts[k]);
                float sc = Mathf.Clamp(Mathf.Sqrt(list.Count / (float)Mathf.Max(1, n)), 1f, twig ? 3f : 6f);
                for (int i = 0; i < n; i++)
                {
                    var cd = list[i]; int b = mv.Count;
                    for (int q = 0; q < 4; q++) { mv.Add(cd.c + (cd.p[q] - cd.c) * sc); mn.Add(cd.n); mt.Add(cd.t); mu.Add(cd.uv[q]); }
                    subs[kv.Key].AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
                }
                total += n * 2;
            }
            var o = new Mesh { indexFormat = mv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            o.SetVertices(mv); o.SetNormals(mn); o.SetTangents(mt); o.SetUVs(0, mu);
            o.subMeshCount = subs.Count; for (int s = 0; s < subs.Count; s++) o.SetTriangles(subs[s], s, false);
            o.RecalculateBounds(); Object.DestroyImmediate(m);
            string mp = $"{GEN}/{name}_tree_lod{k}.asset"; AssetDatabase.DeleteAsset(mp); AssetDatabase.CreateAsset(o, mp);
            Debug.Log($"DIAG lod {name} k={k} trunkTris={TriCount(work, level)} cardTris={total} verts={o.vertexCount}");
            var c = new GameObject("LOD" + k); c.transform.SetParent(root.transform, false);
            c.AddComponent<MeshFilter>().sharedMesh = o;
            var r = c.AddComponent<MeshRenderer>(); r.sharedMaterials = mats; if (k > 0) r.shadowCastingMode = ShadowCastingMode.Off;
            lods.Add(new LOD(heights[k], new Renderer[] { r }));
            level++;
        }
        root.AddComponent<LODGroup>().SetLODs(lods.ToArray());
        AssetDatabase.DeleteAsset($"{GEN}/{name}_tree_mesh.asset");
        Object.DestroyImmediate(work);
        return root;
    }

    static int UfFind(int[] p, int x) { while (p[x] != x) { p[x] = p[p[x]]; x = p[x]; } return x; }

    static Card? FitCard(HashSet<int> vs, List<Vector3> P, List<Vector3> N, List<Vector2> UV)
    {
        if (UV.Count == 0 || vs.Count < 3) return null;
        // least squares: P = A*u + B*v + C
        double suu = 0, suv = 0, svv = 0, su = 0, sv = 0, cnt = vs.Count; Vector3 spu = Vector3.zero, spv = Vector3.zero, sp = Vector3.zero, sn = Vector3.zero;
        Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = new Vector2(float.MinValue, float.MinValue);
        foreach (int i in vs)
        {
            var uv = UV[i]; var p = P[i];
            suu += uv.x * uv.x; suv += uv.x * uv.y; svv += uv.y * uv.y; su += uv.x; sv += uv.y;
            spu += p * uv.x; spv += p * uv.y; sp += p; if (N.Count > 0) sn += N[i];
            mn = Vector2.Min(mn, uv); mx = Vector2.Max(mx, uv);
        }
        var M = new Matrix4x4(); M.SetRow(0, new Vector4((float)suu, (float)suv, (float)su, 0)); M.SetRow(1, new Vector4((float)suv, (float)svv, (float)sv, 0)); M.SetRow(2, new Vector4((float)su, (float)sv, (float)cnt, 0)); M.SetRow(3, new Vector4(0, 0, 0, 1));
        if (Mathf.Abs(M.determinant) < 1e-12f) return null;
        var Mi = M.inverse; var A = Vector3.zero; var B = Vector3.zero; var C = Vector3.zero;
        for (int ax = 0; ax < 3; ax++)
        {
            var rhs = new Vector4(spu[ax], spv[ax], sp[ax], 0); var x = Mi * rhs;
            A[ax] = x.x; B[ax] = x.y; C[ax] = x.z;
        }
        var cd = new Card { uv = new[] { new Vector2(mn.x, mn.y), new Vector2(mx.x, mn.y), new Vector2(mx.x, mx.y), new Vector2(mn.x, mx.y) } };
        cd.p = new Vector3[4]; for (int q = 0; q < 4; q++) cd.p[q] = A * cd.uv[q].x + B * cd.uv[q].y + C;
        cd.c = (cd.p[0] + cd.p[1] + cd.p[2] + cd.p[3]) / 4;
        var fn = Vector3.Cross(A, B); var n = sn.sqrMagnitude > 1e-8f ? sn.normalized : fn.normalized;
        if (Vector3.Dot(fn, n) < 0) n = -n;
        cd.n = n; cd.t = new Vector4(A.normalized.x, A.normalized.y, A.normalized.z, Vector3.Dot(Vector3.Cross(n, A), B) < 0 ? -1 : 1);
        float size = (cd.p[2] - cd.p[0]).magnitude; if (size > 3f || float.IsNaN(size)) return null;
        return cd;
    }

    static int TriCount(Mesh m, int level) { int t = 0; for (int s = 0; s < m.subMeshCount; s++) t += (int)m.GetLod(s, Mathf.Min(level, m.lodCount - 1)).indexCount / 3; return t; }

    static Mesh ExtractLod(Mesh m, int level)
    {
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tans = new List<Vector4>(); var uvs = new List<Vector2>();
        m.GetVertices(verts); m.GetNormals(norms); m.GetTangents(tans); m.GetUVs(0, uvs);
        var map = new Dictionary<int, int>(); var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>(); var nu = new List<Vector2>();
        var subs = new List<List<int>>();
        using (var data = Mesh.AcquireReadOnlyMeshData(m))
        {
            var d = data[0]; var raw = d.GetIndexData<uint>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var sd = m.GetSubMesh(s); var lr = m.GetLod(s, Mathf.Min(level, m.lodCount - 1));
                int start = (int)lr.indexStart; if (s > 0 && start < sd.indexStart) start += sd.indexStart;
                var list = new List<int>((int)lr.indexCount);
                for (int i = 0; i < lr.indexCount; i++)
                {
                    int vi = (int)raw[start + i] + sd.baseVertex;
                    if (!map.TryGetValue(vi, out int ni)) { ni = nv.Count; map[vi] = ni; nv.Add(verts[vi]); if (norms.Count > 0) nn.Add(norms[vi]); if (tans.Count > 0) nt.Add(tans[vi]); if (uvs.Count > 0) nu.Add(uvs[vi]); }
                    list.Add(ni);
                }
                subs.Add(list);
            }
        }
        var o = new Mesh { indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        o.SetVertices(nv); if (nn.Count > 0) o.SetNormals(nn); if (nt.Count > 0) o.SetTangents(nt); if (nu.Count > 0) o.SetUVs(0, nu);
        o.subMeshCount = subs.Count; for (int s = 0; s < subs.Count; s++) o.SetTriangles(subs[s], s, false);
        o.RecalculateBounds(); o.UploadMeshData(false);
        return o;
    }

    static Bounds Bounds(GameObject g) { var rs = g.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b; }

    // ---------- water ----------
    static void BuildWater()
    {
        var m = new Material(Shader.Find("NinjaWorld/Water")); AssetDatabase.CreateAsset(m, $"{GEN}/Water.mat");
        var w = GameObject.CreatePrimitive(PrimitiveType.Plane); w.name = "Water";
        Object.DestroyImmediate(w.GetComponent<Collider>());
        w.transform.position = new Vector3(0, World.WaterLevel, 0); w.transform.localScale = new Vector3(Size / 10f, 1, Size / 10f);
        var r = w.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ---------- village ----------
    static Material wood, darkWood, plaster, roof, stone, red, paper;
    static GameObject BuildVillage(Terrain t)
    {
        wood = TexMat("hinoki_planks", "Wood", Color.white, 0.25f, new Vector2(1, 1));
        darkWood = TexMat("japanese_cedar_planks", "DarkWood", new Color(0.45f, 0.35f, 0.3f), 0.2f, Vector2.one);
        if (!darkWood.GetTexture("_BaseMap")) darkWood = TexMat("hinoki_planks", "DarkWood", new Color(0.35f, 0.25f, 0.2f), 0.2f, Vector2.one);
        plaster = Mat("Plaster", null, null, new Color(0.88f, 0.85f, 0.78f), 0.1f);
        roof = TexMat("grey_roof_tiles", "Roof", new Color(0.55f, 0.58f, 0.62f), 0.35f, new Vector2(2, 2));
        stone = TexMat("japanese_stone_wall", "Stone", Color.white, 0.15f, Vector2.one);
        red = Mat("Lacquer", null, null, new Color(0.62f, 0.07f, 0.04f), 0.55f);
        paper = Mat("Paper", null, null, new Color(1f, 0.85f, 0.6f), 0.1f);
        paper.EnableKeyword("_EMISSION"); paper.SetColor("_EmissionColor", new Color(2.2f, 1.2f, 0.45f)); paper.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

        var root = new GameObject("Village");
        // houses ring
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2 + 0.2f, r = 22f + (i % 2) * 22f;
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            if (PathDist(p.x, p.z) < 7f) continue;
            p.y = Ground(t, p);
            var h = House(root.transform, 5f + (float)rng.NextDouble() * 3f, 4f + (float)rng.NextDouble() * 2f, i % 3 == 0);
            h.transform.position = p; h.transform.rotation = Quaternion.LookRotation(-new Vector3(p.x, 0, p.z).normalized);
        }
        var pag = Pagoda(root.transform); pag.transform.position = new Vector3(0, Ground(t, Vector3.zero), 0);
        foreach (var p in new[] { new Vector3(0, 0, 60), new Vector3(0, 0, -60), new Vector3(60, 0, 0), new Vector3(-60, 0, 0), new Vector3(0, 0, 100) })
        {
            var g = Torii(root.transform); var pos = new Vector3(p.x + (p.z != 0 ? Mathf.Sin(p.z * 0.025f) * 8f : 0), 0, p.z + (p.x != 0 ? Mathf.Sin(p.x * 0.03f) * 6f : 0)); pos.y = Ground(t, pos);
            g.transform.position = pos; g.transform.rotation = Quaternion.LookRotation(p.x != 0 ? Vector3.right : Vector3.forward);
        }
        for (int i = 0; i < 16; i++)
        {
            float a = i / 16f * Mathf.PI * 2; Vector3 p = new Vector3(Mathf.Cos(a) * 30f, 0, Mathf.Sin(a) * 30f); p.y = Ground(t, p);
            var l = Lantern(root.transform, i % 4 == 0); l.transform.position = p;
        }
        return root;
    }

    static float Ground(Terrain t, Vector3 p) => t.SampleHeight(p) + t.transform.position.y;

    static GameObject Box(Transform parent, Material m, Vector3 pos, Vector3 scale, Vector3? euler = null, bool collider = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.transform.SetParent(parent, false);
        g.transform.localPosition = pos; g.transform.localScale = scale; g.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
        g.GetComponent<Renderer>().sharedMaterial = m; if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>()); g.isStatic = true;
        ScaleUV(g, scale); return g;
    }
    static GameObject Cyl(Transform parent, Material m, Vector3 pos, Vector3 scale, bool collider = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); g.transform.SetParent(parent, false);
        g.transform.localPosition = pos; g.transform.localScale = scale; g.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Object.DestroyImmediate(g.GetComponent<Collider>()); g.isStatic = true; return g;
    }
    static Dictionary<Vector3, Mesh> uvCache = new Dictionary<Vector3, Mesh>();
    static void ScaleUV(GameObject g, Vector3 s)
    {
        var key = new Vector3(Mathf.Round(s.x * 4) / 4, Mathf.Round(s.y * 4) / 4, Mathf.Round(s.z * 4) / 4);
        if (!uvCache.TryGetValue(key, out var mesh))
        {
            mesh = Object.Instantiate(g.GetComponent<MeshFilter>().sharedMesh);
            var v = mesh.vertices; var n = mesh.normals; var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = Vector3.Scale(v[i], key) * 0.5f; Vector3 an = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
                uv[i] = an.x > 0.5f ? new Vector2(p.z, p.y) : an.y > 0.5f ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
            }
            mesh.uv = uv; AssetDatabase.CreateAsset(mesh, $"{GEN}/box_{uvCache.Count}.asset"); uvCache[key] = mesh;
        }
        g.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    static GameObject House(Transform parent, float w, float d, bool twoStory)
    {
        var h = new GameObject("House"); h.transform.SetParent(parent, false);
        float wallH = twoStory ? 5.2f : 3f;
        Box(h.transform, stone, new Vector3(0, -0.2f, 0), new Vector3(w + 0.6f, 1.0f, d + 0.6f));
        Box(h.transform, plaster, new Vector3(0, 0.3f + wallH / 2, 0), new Vector3(w, wallH, d));
        for (int i = 0; i <= 4; i++) { float x = -w / 2 + i * w / 4; Box(h.transform, darkWood, new Vector3(x, 0.3f + wallH / 2, d / 2 + 0.06f), new Vector3(0.2f, wallH, 0.12f), null, false); Box(h.transform, darkWood, new Vector3(x, 0.3f + wallH / 2, -d / 2 - 0.06f), new Vector3(0.2f, wallH, 0.12f), null, false); }
        Box(h.transform, darkWood, new Vector3(0, 0.3f + wallH * 0.5f, d / 2 + 0.07f), new Vector3(w, 0.18f, 0.12f), null, false);
        Box(h.transform, wood, new Vector3(0, 1.3f, d / 2 + 0.08f), new Vector3(1.4f, 2f, 0.1f), null, false);
        Roof(h.transform, w + 1.8f, d + 1.8f, 0.3f + wallH);
        if (twoStory) Roof(h.transform, w + 2.6f, d + 2.6f, 2.9f, 0.6f);
        return h;
    }

    static void Roof(Transform parent, float w, float d, float y, float rise = 1.0f)
    {
        float pitch = 28f, half = d / 2f, slope = half / Mathf.Cos(pitch * Mathf.Deg2Rad);
        for (int s = -1; s <= 1; s += 2)
            Box(parent, roof, new Vector3(0, y + Mathf.Tan(pitch * Mathf.Deg2Rad) * half / 2 * rise, s * half / 2), new Vector3(w, 0.22f, slope * 1.02f), new Vector3(s * pitch * rise, 0, 0));
        Box(parent, darkWood, new Vector3(0, y + Mathf.Tan(pitch * Mathf.Deg2Rad) * half * rise, 0), new Vector3(w + 0.3f, 0.3f, 0.35f), null, false);
    }

    static GameObject Pagoda(Transform parent)
    {
        var g = new GameObject("Pagoda"); g.transform.SetParent(parent, false);
        Box(g.transform, stone, new Vector3(0, 0.2f, 0), new Vector3(10, 1.4f, 10));
        float y = 0.9f, s = 7f;
        for (int i = 0; i < 4; i++)
        {
            Box(g.transform, i == 0 ? plaster : wood, new Vector3(0, y + 1.3f, 0), new Vector3(s, 2.6f, s));
            for (int c = 0; c < 4; c++) { float ox = (c % 2 == 0 ? -1 : 1) * s / 2, oz = (c < 2 ? -1 : 1) * s / 2; Box(g.transform, red, new Vector3(ox, y + 1.3f, oz), new Vector3(0.35f, 2.6f, 0.35f), null, false); }
            y += 2.6f;
            Box(g.transform, roof, new Vector3(0, y + 0.2f, 0), new Vector3(s + 3.2f, 0.35f, s + 3.2f));
            Box(g.transform, roof, new Vector3(0, y + 0.55f, 0), new Vector3(s + 1.6f, 0.4f, s + 1.6f), null, false);
            y += 0.7f; s *= 0.8f;
        }
        Cyl(g.transform, red, new Vector3(0, y + 2f, 0), new Vector3(0.25f, 2.2f, 0.25f), false);
        return g;
    }

    static GameObject Torii(Transform parent)
    {
        var g = new GameObject("Torii"); g.transform.SetParent(parent, false);
        Cyl(g.transform, red, new Vector3(-3, 2.6f, 0), new Vector3(0.6f, 2.6f, 0.6f)); Cyl(g.transform, red, new Vector3(3, 2.6f, 0), new Vector3(0.6f, 2.6f, 0.6f));
        Box(g.transform, red, new Vector3(0, 4.3f, 0), new Vector3(7.6f, 0.4f, 0.45f), null, false);
        Box(g.transform, darkWood, new Vector3(0, 5.35f, 0), new Vector3(9.2f, 0.45f, 0.7f), null, false);
        Box(g.transform, red, new Vector3(0, 5.05f, 0), new Vector3(8.6f, 0.3f, 0.55f), null, false);
        Box(g.transform, darkWood, new Vector3(0, 4.7f, 0), new Vector3(0.35f, 0.75f, 0.3f), null, false);
        return g;
    }

    static GameObject Lantern(Transform parent, bool light)
    {
        var g = new GameObject("Lantern"); g.transform.SetParent(parent, false);
        Box(g.transform, stone, new Vector3(0, 0.5f, 0), new Vector3(0.35f, 1f, 0.35f));
        Box(g.transform, stone, new Vector3(0, 1.05f, 0), new Vector3(0.7f, 0.15f, 0.7f), null, false);
        Box(g.transform, paper, new Vector3(0, 1.35f, 0), new Vector3(0.45f, 0.45f, 0.45f), null, false);
        Box(g.transform, stone, new Vector3(0, 1.68f, 0), new Vector3(0.85f, 0.2f, 0.85f), new Vector3(0, 45, 0), false);
        if (light) { var l = new GameObject("Light").AddComponent<Light>(); l.transform.SetParent(g.transform, false); l.transform.localPosition = new Vector3(0, 1.4f, 0); l.type = LightType.Point; l.range = 7; l.intensity = 2.5f; l.color = new Color(1f, 0.7f, 0.4f); l.shadows = LightShadows.None; }
        return g;
    }

    static void ScatterRocks(Terrain t)
    {
        var root = new GameObject("Rocks");
        var prefabs = new[] { NaturePrefab("boulder_01"), NaturePrefab("namaqualand_boulder_02") }.Where(p => p).ToArray();
        int placed = 0;
        for (int i = 0; i < 2000 && placed < 120; i++)
        {
            float x = (float)(rng.NextDouble() * 2 - 1) * 220, z = (float)(rng.NextDouble() * 2 - 1) * 220, r = Mathf.Sqrt(x * x + z * z);
            if (r < 50 || PathDist(x, z) < 5) continue;
            var p = new Vector3(x, 0, z); p.y = Ground(t, p) - 0.3f;
            var g = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[rng.Next(prefabs.Length)], root.transform);
            g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, (float)rng.NextDouble() * 360, 0);
            g.transform.localScale = Vector3.one * (0.6f + (float)rng.NextDouble() * 1.6f);
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>()) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            g.isStatic = true; placed++;
        }
    }

    // ---------- lighting ----------
    static void BuildLighting()
    {
        var sunGo = new GameObject("Sun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.93f, 0.82f); sun.intensity = 1.6f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f;
        sunGo.transform.rotation = Quaternion.Euler(38f, -35f, 0);
        var hdr = AssetDatabase.LoadAssetAtPath<Cubemap>($"{TP}/HDRI/kloofendal_48d_partly_cloudy_puresky_2k.hdr");
        var sky = new Material(Shader.Find("Skybox/Cubemap")); sky.SetTexture("_Tex", hdr); sky.SetFloat("_Exposure", 1.0f); sky.SetFloat("_Rotation", 30f);
        AssetDatabase.CreateAsset(sky, $"{GEN}/Sky.mat");
        RenderSettings.skybox = sky; RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.8f); RenderSettings.ambientEquatorColor = new Color(0.45f, 0.48f, 0.45f); RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom; RenderSettings.customReflectionTexture = hdr; RenderSettings.reflectionIntensity = 0.8f;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.0028f; RenderSettings.fogColor = new Color(0.68f, 0.76f, 0.84f);

        var vol = new GameObject("PostFX").AddComponent<Volume>(); vol.isGlobal = true;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(prof, $"{GEN}/PostFX.asset");
        var tm = prof.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
        var bl = prof.Add<Bloom>(true); bl.intensity.Override(0.6f); bl.threshold.Override(1.1f); bl.scatter.Override(0.6f);
        var ca = prof.Add<ColorAdjustments>(true); ca.postExposure.Override(0.0f); ca.contrast.Override(15f); ca.saturation.Override(10f);
        var vg = prof.Add<Vignette>(true); vg.intensity.Override(0.22f);
        var wb = prof.Add<WhiteBalance>(true); wb.temperature.Override(6f);
        foreach (var c in prof.components) AssetDatabase.AddObjectToAsset(c, prof);
        vol.sharedProfile = prof;
    }

    // ---------- animation ----------
    static AnimatorController BuildAnimator()
    {
        foreach (var f in new[] { $"{TP}/Animations/UAL1_Standard.fbx", $"{TP}/Animations/UAL2_Standard.fbx" })
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(f);
            if (mi.clipAnimations.Length == 0 || mi.clipAnimations.Any(c => c.name.Contains("|")))
            {
                mi.clipAnimations = mi.defaultClipAnimations.Select(c =>
                {
                    string n = c.takeName; int bar = n.LastIndexOf('|'); if (bar >= 0) n = n.Substring(bar + 1);
                    c.name = n; c.loopTime = n.Contains("Loop") || n == "Sword_Idle";
                    c.lockRootRotation = true; c.keepOriginalOrientation = true; c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.lockRootPositionXZ = true; c.keepOriginalPositionXZ = true;
                    return c;
                }).ToArray();
            }
            mi.SaveAndReimport();
            AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }
        var clips = ReadFighterClips();
        Debug.Log("CLIPS: " + string.Join(",", clips.Keys));
        string path = $"{GEN}/Fighter.controller";
        AssetDatabase.DeleteAsset(path);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(path);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("ActionSpeed", AnimatorControllerParameterType.Float);
        ac.parameters = ac.parameters.Select(p => { if (p.name == "ActionSpeed") p.defaultFloat = 1; return p; }).ToArray();
        var layers = ac.layers;
        layers[0].iKPass = true;
        ac.layers = layers;
        var sm = layers[0].stateMachine;
        sm.defaultState = AddLocomotion(ac, "Locomotion", clips, "Sword_Idle");
        foreach (var n in new[] { "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Sword_Heavy_Combo", "Sword_Regular_Combo", "Sword_Dash", "Roll", "Hit_Chest", "Hit_Knockback", "Death01", "NinjaJump_Start", "NinjaJump_Idle_Loop", "NinjaJump_Land", "OverhandThrow", "Idle_Loop" })
        {
            if (!clips.TryGetValue(n, out var c)) { Debug.LogWarning("no clip " + n); continue; }
            AddAction(sm, n, c);
        }
        AddCombatAnimations(ac, clips);
        EditorUtility.SetDirty(ac);
        return ac;
    }

    [MenuItem("Ninja/Update Combat Animations")]
    public static void UpdateCombatAnimations()
    {
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>($"{GEN}/Fighter.controller");
        AddCombatAnimations(controller, ReadFighterClips());
        AssetDatabase.SaveAssets();
    }

    static Dictionary<string, AnimationClip> ReadFighterClips()
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var file in new[] { $"{TP}/Animations/UAL1_Standard.fbx", $"{TP}/Animations/UAL2_Standard.fbx" })
            foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>())
                if (!clip.name.StartsWith("__preview")) clips[clip.name.Substring(clip.name.LastIndexOf('|') + 1)] = clip;
        return clips;
    }

    static void AddCombatAnimations(AnimatorController controller, Dictionary<string, AnimationClip> clips)
    {
        var machine = controller.layers[0].stateMachine;
        var names = new HashSet<string>(machine.states.Select(child => child.state.name));
        if (names.Add("UnarmedLocomotion")) AddLocomotion(controller, "UnarmedLocomotion", clips, "Idle_Loop");
        foreach (string name in new[] { "Punch_Jab", "Punch_Cross", "Sword_Attack", "Unarmed_Kick" })
            if (names.Add(name)) AddAction(machine, name, clips[name == "Unarmed_Kick" ? "Idle_Loop" : name]);
        EditorUtility.SetDirty(machine);
        EditorUtility.SetDirty(controller);
    }

    static AnimatorState AddLocomotion(AnimatorController controller, string name, Dictionary<string, AnimationClip> clips, string idle)
    {
        var state = controller.CreateBlendTreeInController(name, out var tree, 0);
        tree.blendParameter = "Speed";
        tree.blendType = BlendTreeType.Simple1D;
        tree.useAutomaticThresholds = false;
        tree.AddChild(clips.GetValueOrDefault(idle) ?? clips["Idle_Loop"], 0f);
        tree.AddChild(clips["Walk_Loop"], 0.3f);
        tree.AddChild(clips["Jog_Fwd_Loop"], 0.66f);
        tree.AddChild(clips["Sprint_Loop"], 1f);
        return state;
    }

    static void AddAction(AnimatorStateMachine machine, string name, AnimationClip clip)
    {
        var state = machine.AddState(name);
        state.motion = clip;
        state.speedParameterActive = true;
        state.speedParameter = "ActionSpeed";
    }

    // ---------- characters ----------
    static Material Charmat(string name, string baseTex, string normal, string orm, Color tint)
    {
        string d = $"{TP}/Characters/Textures";
        var m = Mat(name, Tex($"{d}/{baseTex}"), normal != null ? Tex($"{d}/{normal}") : null, tint, 0.3f);
        return m;
    }

    static GameObject BuildFighter(string name, AnimatorController ac, Material outfit, Material skin, Material blade, Color? bladeTint, bool player, NinjaKind kind)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{TP}/Characters/Male_Ranger.fbx");
        var root = new GameObject(name);
        var model = (GameObject)Object.Instantiate(fbx, root.transform); model.name = "Model";
        // The ranger mesh faces local -Z, while the character controllers face +Z.
        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        float scale = kind == NinjaKind.Elite ? 1.18f : 1f;
        model.transform.localScale = Vector3.one * scale;
        foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            bool isSkin = r.name == "Head" || r.name.Contains("Body") && false;
            var mats = new Material[r.sharedMesh.subMeshCount];
            for (int i = 0; i < mats.Length; i++) mats[i] = r.name == "Head" ? skin : outfit;
            r.sharedMaterials = mats; r.updateWhenOffscreen = false;
            if (!player && r.name == "Male_Ranger_Acc_Pauldron") r.enabled = kind == NinjaKind.Elite;
        }
        var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
        anim.runtimeAnimatorController = ac; anim.applyRootMotion = false;
        if (player) SetupPlayerModel(anim);
        var cc = root.AddComponent<CharacterController>(); cc.height = 1.8f * scale; cc.radius = 0.35f * scale; cc.center = new Vector3(0, 0.92f * scale, 0); cc.stepOffset = 0.45f; cc.slopeLimit = 50;
        SetLayer(root, World.CharacterLayer);
        var a = root.AddComponent<Anim>(); a.animator = anim;
        var h = root.AddComponent<Health>();
        var hand = model.GetComponentsInChildren<Transform>().First(t => t.name == "hand_r");
        var holder = new GameObject("KatanaMount").transform; holder.SetParent(hand, false);
        holder.localPosition = new Vector3(0.0f, 0.08f, 0.0f); holder.localRotation = Quaternion.Euler(0, 0, -90);
        var holderS = holder.gameObject.AddComponent<KatanaMount>();
        holderS.bladeMat = blade; holderS.wrap = Mat("Wrap", null, null, new Color(0.08f, 0.06f, 0.05f), 0.2f); holderS.guard = Mat("Guard", null, null, new Color(0.6f, 0.5f, 0.3f), 0.7f, 1f);
        return root;
    }

    static void SetupPlayerModel(Animator animator)
    {
        var model = animator.transform;
        var head = animator.GetBoneTransform(HumanBodyBones.Head);
        var faceAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{TP}/Characters/RangerFace.fbx");
        var face = Object.Instantiate(faceAsset, model);
        face.name = "Ranger Face";
        face.transform.SetParent(head, true);

        string textures = $"{TP}/Characters/Textures";
        var skin = Mat("RangerFaceSkin", Tex($"{textures}/T_Superhero_Male_Dark.png"), null, Color.white, 0.3f);
        var eyes = Mat("RangerFaceEyes", Tex($"{textures}/T_Eye_Brown.png"), null, Color.white, 0.45f);
        var brows = Mat("RangerFaceBrows", null, null, new Color(0.08f, 0.05f, 0.04f), 0.2f);
        foreach (var renderer in face.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.sharedMaterial = renderer.name switch
            {
                "Eyes" => eyes,
                "Eyebrows" => brows,
                _ => skin
            };
        }
        SetLayer(face, World.CharacterLayer);
    }

    static void SetLayer(GameObject g, int l) { foreach (var t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = l; }

    static GameManager BuildGameplay(Terrain terrain, AnimatorController ac)
    {
        var steel = Mat("Steel", null, null, new Color(0.85f, 0.87f, 0.9f), 0.92f, 1f);
        var heroOutfit = Charmat("HeroOutfit", "T_Ranger_BaseColor.png", "T_Ranger_Normal.png", null, Color.white);
        var skin = Charmat("Skin", "T_Regular_Male_Dark_BaseColor.png", "T_Regular_Male_Normal.png", null, new Color(1f, 0.9f, 0.82f));
        var ninjaOutfit = Charmat("NinjaOutfit", "T_Ranger_3_BaseColor.png", "T_Ranger_Normal.png", null, new Color(0.16f, 0.16f, 0.19f));
        var throwerOutfit = Charmat("ThrowerOutfit", "T_Ranger_3_BaseColor.png", "T_Ranger_Normal.png", null, new Color(0.3f, 0.14f, 0.38f));
        var eliteOutfit = Charmat("EliteOutfit", "T_Ranger_3_BaseColor.png", "T_Ranger_Normal.png", null, new Color(0.55f, 0.12f, 0.08f));
        var ninjaSkin = Charmat("NinjaSkin", "T_Regular_Male_Dark_BaseColor.png", "T_Regular_Male_Normal.png", null, new Color(0.6f, 0.52f, 0.48f));

        var spawn = new Vector3(0, 0, -40); spawn.y = Ground(terrain, spawn) + 0.2f;
        var player = BuildFighter("Player", ac, heroOutfit, skin, steel, null, true, NinjaKind.Blade);
        player.transform.position = spawn;
        var pl = player.AddComponent<Player>(); pl.anim = player.GetComponent<Anim>(); pl.health = player.GetComponent<Health>(); pl.health.max = 120;

        var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 55; cam.nearClipPlane = 0.15f; cam.farClipPlane = 600;
        var acd = camGo.AddComponent<UniversalAdditionalCameraData>(); acd.renderPostProcessing = true; acd.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        camGo.AddComponent<AudioListener>();
        var rig = camGo.AddComponent<CameraRig>(); rig.target = player.transform; rig.obstacles = ~(1 << World.CharacterLayer | 1 << 2);
        pl.cam = rig;

        var prefabs = new Dictionary<NinjaKind, GameObject>();
        var shur = BuildShuriken(steel);
        foreach (var (k, outfit) in new[] { (NinjaKind.Blade, ninjaOutfit), (NinjaKind.Thrower, throwerOutfit), (NinjaKind.Elite, eliteOutfit) })
        {
            var n = BuildFighter("Ninja_" + k, ac, outfit, ninjaSkin, steel, null, false, k);
            var nj = n.AddComponent<Ninja>(); nj.kind = k; nj.anim = n.GetComponent<Anim>(); nj.health = n.GetComponent<Health>(); nj.shurikenPrefab = shur;
            nj.health.max = k == NinjaKind.Elite ? 160 : k == NinjaKind.Thrower ? 50 : 70;
            nj.speed = k == NinjaKind.Elite ? 3.6f : 4.6f; nj.damage = k == NinjaKind.Elite ? 24 : 13;
            var pf = PrefabUtility.SaveAsPrefabAsset(n, $"{GEN}/Ninja_{k}.prefab"); Object.DestroyImmediate(n); prefabs[k] = pf;
        }
        var pickup = BuildPickup();

        var gmGo = new GameObject("Game");
        var gm = gmGo.AddComponent<GameManager>(); gm.player = pl; gm.playerSpawn = spawn;
        gm.bladePrefab = prefabs[NinjaKind.Blade]; gm.throwerPrefab = prefabs[NinjaKind.Thrower]; gm.elitePrefab = prefabs[NinjaKind.Elite]; gm.pickupPrefab = pickup;
        gm.hud = gmGo.AddComponent<Hud>();
        var fxm = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.DeleteAsset($"{GEN}/Fx.mat"); AssetDatabase.CreateAsset(fxm, $"{GEN}/Fx.mat");
        gm.fxMaterial = fxm;
        gmGo.AddComponent<DemoBot>();
        return gm;
    }

    static GameObject BuildShuriken(Material steel)
    {
        var root = new GameObject("Shuriken"); var spin = new GameObject("Spin"); spin.transform.SetParent(root.transform, false);
        for (int i = 0; i < 4; i++) { var b = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.DestroyImmediate(b.GetComponent<Collider>()); b.transform.SetParent(spin.transform, false); b.transform.localScale = new Vector3(0.32f, 0.015f, 0.07f); b.transform.localRotation = Quaternion.Euler(0, i * 45f, 0); b.GetComponent<Renderer>().sharedMaterial = steel; }
        root.AddComponent<Shuriken>();
        var pf = PrefabUtility.SaveAsPrefabAsset(root, $"{GEN}/Shuriken.prefab"); Object.DestroyImmediate(root); return pf;
    }

    static GameObject BuildPickup()
    {
        var m = Mat("Orb", null, null, new Color(0.3f, 1f, 0.45f), 0.9f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.4f, 2.5f, 0.8f));
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = "HealthOrb"; Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.localScale = Vector3.one * 0.4f; g.GetComponent<Renderer>().sharedMaterial = m; g.AddComponent<Pickup>();
        var pf = PrefabUtility.SaveAsPrefabAsset(g, $"{GEN}/HealthOrb.prefab"); Object.DestroyImmediate(g); return pf;
    }
}
