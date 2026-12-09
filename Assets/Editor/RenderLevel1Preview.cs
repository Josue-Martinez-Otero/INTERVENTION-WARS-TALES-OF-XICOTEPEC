using System.IO;
using System.Text;
using UnityEngine;

// Renderiza el Nivel 1 desde camaras temporales colocadas SOBRE el terreno
// (usa SampleHeight para no quedar enterradas) y guarda PNG para verificacion.
public static class RenderLevel1Preview
{
    public static string Execute()
    {
        var log = new StringBuilder();
        Directory.CreateDirectory("Heightmaps");
        var terrain = Object.FindAnyObjectByType<Terrain>();
        if (!terrain) return "no hay Terrain";

        float H(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;

        // primer plano: camara baja mirando el bosque
        var camA = new Vector3(80f, H(80f, -150f) + 42f, -150f);
        var tgtA = new Vector3(-15f, H(-15f, -20f) + 15f, -20f);
        Shot("preview_level1_close.png", camA, tgtA, 55f, terrain);
        log.AppendLine($"close: cam={camA} -> {tgtA}");

        // plano general: vista aerea del valle
        var camB = new Vector3(-280f, H(-280f, -330f) + 300f, -330f);
        var tgtB = new Vector3(30f, H(30f, 30f) + 30f, 30f);
        Shot("preview_level1_wide.png", camB, tgtB, 50f, terrain);
        log.AppendLine($"wide: cam={camB} -> {tgtB}");

        return log.ToString();
    }

    static void Shot(string file, Vector3 pos, Vector3 look, float fov, Terrain terrain)
    {
        var go = new GameObject("__tmpPreviewCam");
        var cam = go.AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 4000f;
        cam.transform.position = pos;
        cam.transform.LookAt(look);
        cam.clearFlags = CameraClearFlags.Skybox;

        var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        File.WriteAllBytes(Path.Combine("Heightmaps", file), tex.EncodeToPNG());
        cam.targetTexture = null;
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
    }
}
