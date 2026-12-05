using System.Linq;
using UnityEditor;
using UnityEngine;

public class ImportSetup : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        var mi = (ModelImporter)assetImporter;
        if (!assetPath.StartsWith("Assets/ThirdParty")) return;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        if (assetPath.EndsWith("/Characters/RangerFace.fbx"))
        {
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
        }
        else if (assetPath.Contains("/Characters/"))
        {
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = false;
        }
        else if (assetPath.Contains("/Animations/"))
        {
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
        }
        else
        {
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.isReadable = true;
            mi.meshCompression = ModelImporterMeshCompression.Medium;
        }
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/ThirdParty")) return;
        var ti = (TextureImporter)assetImporter;
        string p = assetPath.ToLower();
        if (p.EndsWith(".hdr"))
        {
            ti.textureShape = TextureImporterShape.TextureCube;
            ti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }
        if (p.Contains("_nor") || p.Contains("normal")) ti.textureType = TextureImporterType.NormalMap;
        if (p.Contains("rough") || p.Contains("_orm") || p.Contains("_arm") || p.Contains("_ao") || p.Contains("_disp") || p.Contains("alpha")) ti.sRGBTexture = false;
        ti.maxTextureSize = p.Contains("/characters/") ? 2048 : 1024;
        ti.mipmapEnabled = true;
        ti.isReadable = p.Contains("/textures/") || p.Contains("alpha") || p.Contains("rough") || p.Contains("diff");
        if (p.Contains("alpha") || p.Contains("leaves") || p.Contains("twig") || p.Contains("grass") || p.Contains("fern")) ti.alphaIsTransparency = true;

        if (p.Contains("/japanese_cedar_planks/") || p.Contains("/plaster_007/") || p.Contains("/paving_stones_070/"))
        {
            ti.isReadable = false;
            var mobile = ti.GetPlatformTextureSettings("iPhone");
            mobile.overridden = true;
            mobile.maxTextureSize = 1024;
            mobile.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(mobile);
        }
    }
}
