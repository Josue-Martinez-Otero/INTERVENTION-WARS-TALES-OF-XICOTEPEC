using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Sustituye las texturas de sandbox (256px borrosas) por las del bosque de niebla,
// con importacion correcta para terreno: Repeat, sRGB, mipmaps y anisotropico.
public static class Level1TerrainTextures
{
    const string LayerMoss = "Assets/Materials/Terrain/TL_Moss_Sandbox.terrainlayer";
    const string LayerRock = "Assets/Materials/Terrain/TL_Rock_Sandbox.terrainlayer";

    public static string Execute()
    {
        var log = new StringBuilder();
        if (!AssetDatabase.IsValidFolder("Assets/Textures/Terrain")) AssetDatabase.CreateFolder("Assets", "Textures");

        string moss = Import("Assets/Generated_Images/cloud_forest_moss_green_tile.png", "Assets/Textures/Terrain/T_CloudForestFloor.png", true, log);
        string rock = Import("Assets/Generated_Images/mountain_rock_tile.png",         "Assets/Textures/Terrain/T_AndesiteRock.png",    false, log);

        Assign(LayerMoss, moss, new Vector2(8f, 8f), Color.white, log);
        Assign(LayerRock, rock, new Vector2(10f, 10f), Color.white, log);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return log.ToString();
    }

    static string Import(string src, string dst, bool replace, StringBuilder log)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        if (existing != null && replace && File.Exists(src))
        {
            AssetDatabase.DeleteAsset(dst);
            log.AppendLine("reemplazado " + dst);
            existing = null;
        }
        if (existing == null)
        {
            if (!File.Exists(src)) { log.AppendLine("falta " + src); return null; }
            var err = AssetDatabase.MoveAsset(src, dst);
            if (err != "") { log.AppendLine("no se pudo mover " + src + ": " + err); return null; }
            log.AppendLine($"movido -> {dst}");
        }

        var ti = AssetImporter.GetAtPath(dst) as TextureImporter;
        if (ti != null)
        {
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.filterMode = FilterMode.Trilinear;
            ti.maxTextureSize = 1024;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.SaveAndReimport();
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        log.AppendLine($"{dst}: {tex.width}x{tex.height} wrap {tex.wrapMode} aniso {tex.anisoLevel}");
        return dst;
    }

    static void Assign(string layerPath, string texPath, Vector2 tile, Color tint, StringBuilder log)
    {
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
        if (!layer) { log.AppendLine("falta " + layerPath); return; }
        var tex = string.IsNullOrEmpty(texPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (!tex) { log.AppendLine("sin textura para " + layerPath); return; }

        layer.diffuseTexture = tex;
        layer.tileSize = tile;
        layer.tileOffset = Vector2.zero;
        layer.diffuseRemapMin = Vector4.zero;
        layer.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f);
        layer.smoothness = 0f;
        layer.metallic = 0f;
        layer.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
        layer.specular = Color.black;
        EditorUtility.SetDirty(layer);
        log.AppendLine($"{layer.name}: tex {tex.name} tile {tile} remapMax ({tint.r:F2},{tint.g:F2},{tint.b:F2}) smooth 0");
    }
}
