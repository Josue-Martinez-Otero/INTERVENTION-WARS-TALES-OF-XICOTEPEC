using System.Collections.Generic;
using System.Text;
using InterventionWars.CameraControl;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace InterventionWars.EditorTools
{
    /// <summary>
    /// Oculta el borde del terreno. El mundo no debe verse "recortado": esta pieza construye un faldón
    /// (Horizon_Apron) cuya orilla interior coincide EXACTAMENTE con la altura del borde del Terrain y
    /// se prolonga hacia fuera ~1.1 km con una caída suave, así que desde dentro no hay vacío ni
    /// acantilado, sólo ladera que se pierde en la niebla. Después ajusta la niebla del escenario y
    /// aprieta los límites de la cámara táctica para que el encuadre no llegue al borde.
    /// </summary>
    public static class AuraHorizonBuilder
    {
        private const string ApronName = "Horizon_Apron";
        private const string MaterialPath = "Assets/Materials/Environment/M_Horizon_Apron.mat";
        private const int PerimeterSegments = 192;
        private static readonly float[] Rings = { 0f, 110f, 260f, 520f, 1100f };
        private const float SlopePerMeter = 0.055f;
        private const float TextureTile = 46f;

        public static void Execute() => Build("Assets/Scenes/Level1_FogForest.unity", 0.0034f, 56f, 340f);
        public static void Execute2() => Build("Assets/Scenes/Level2_HydroDam.unity", 0.0032f, 56f, 340f);
        public static void Execute3() => Build("Assets/Scenes/Level3_CrestBastion.unity", 0.0030f, 56f, 340f);

        public static void Build(string scenePath, float fogDensity, float cameraMargin, float cameraMaxDistance)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) { Debug.LogError($"[Horizon] no abre {scenePath}"); return; }

            Terrain terrain = Terrain.activeTerrain;
            if (!terrain || !terrain.terrainData) { Debug.LogError("[Horizon] sin Terrain"); return; }

            var sb = new StringBuilder();
            sb.AppendLine($"[Horizon] escena={scene.name}");

            var previous = GameObject.Find(ApronName);
            if (previous) Object.DestroyImmediate(previous);

            Material material = GetOrCreateMaterial(terrain);
            var go = BuildApron(terrain, material);
            sb.AppendLine($"[Horizon] {ApronName}: {go.GetComponent<MeshFilter>().sharedMesh.vertexCount} vértices, material={(material ? material.name : "<null>")}");

            // La niebla se come el resto del faldón: en el bosque de niebla es además lo correcto.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = fogDensity;
            sb.AppendLine($"[Horizon] niebla Exp2 densidad={fogDensity}");

            int cams = 0;
            foreach (var cam in Object.FindObjectsByType<RTSCameraController>(FindObjectsSortMode.None))
            {
                var so = new SerializedObject(cam);
                var margin = so.FindProperty("terrainMargin");
                var maxDist = so.FindProperty("maxDistance");
                if (margin != null) margin.floatValue = cameraMargin;
                if (maxDist != null) maxDist.floatValue = cameraMaxDistance;
                so.ApplyModifiedPropertiesWithoutUndo();
                cams++;
                sb.AppendLine($"    cámara '{cam.name}': terrainMargin={cameraMargin} maxDistance={cameraMaxDistance}");
            }

            Undo.RegisterCreatedObjectUndo(go, "Horizon Apron");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine($"[Horizon] {scene.name} guardado (cámaras={cams}).");
            Debug.Log(sb.ToString());
        }

        private static Material GetOrCreateMaterial(Terrain terrain)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing) return existing;

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(MaterialPath)?.Replace('\\', '/') ?? "Assets");

            Texture2D diffuse = null;
            foreach (var layer in terrain.terrainData.terrainLayers)
            {
                if (!layer) continue;
                if (layer.name == "TL_Moss_Sandbox") diffuse = layer.diffuseTexture;
                if (diffuse == null) diffuse = layer.diffuseTexture;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) shader = Shader.Find("Standard");

            var mat = new Material(shader) { name = "M_Horizon_Apron" };
            if (diffuse)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", diffuse);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", diffuse);
                if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", new Vector2(TextureTile, TextureTile));
                if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", new Vector2(TextureTile, TextureTile));
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.26f, 0.32f, 0.22f, 1f));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.26f, 0.32f, 0.22f, 1f));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);

            AssetDatabase.CreateAsset(mat, MaterialPath);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static GameObject BuildApron(Terrain terrain, Material material)
        {
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            int p = PerimeterSegments;

            for (int ring = 0; ring < Rings.Length; ring++)
            {
                float expand = Rings[ring];
                for (int i = 0; i < p; i++)
                {
                    Vector3 flat = PerimeterPoint(origin, size, i / (float)p);
                    Vector3 outward = PerimeterNormal(origin, size, i / (float)p);

                    Vector3 edgePoint = flat;
                    edgePoint.y = terrain.SampleHeight(flat) + origin.y;

                    Vector3 v = edgePoint + outward * expand;
                    if (ring > 0) v.y = edgePoint.y - expand * SlopePerMeter;

                    verts.Add(v);
                    uvs.Add(new Vector2(v.x / TextureTile, v.z / TextureTile));
                }
            }

            for (int ring = 0; ring < Rings.Length - 1; ring++)
            {
                int a = ring * p;
                int b = (ring + 1) * p;
                for (int i = 0; i < p; i++)
                {
                    int i2 = (i + 1) % p;
                    tris.Add(a + i); tris.Add(b + i); tris.Add(b + i2);
                    tris.Add(a + i); tris.Add(b + i2); tris.Add(a + i2);
                }
            }

            var mesh = new Mesh { name = "HorizonApronMesh" };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();

            // El faldón debe mirar hacia arriba: si el bobinado salió invertido se ve desde abajo y
            // desaparece al mirarlo desde la cámara. Se comprueba y se da la vuelta si hace falta.
            Vector3[] normals = mesh.normals;
            float sumY = 0f;
            for (int i = 0; i < normals.Length; i++) sumY += normals[i].y;
            if (sumY < 0f)
            {
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int tmp = tris[i + 1];
                    tris[i + 1] = tris[i + 2];
                    tris[i + 2] = tmp;
                }
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                Debug.Log("[Horizon] faldón con bobinado invertido corregido");
            }

            mesh.RecalculateBounds();

            var go = new GameObject(ApronName);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
                AssetDatabase.CreateFolder("Assets", "Meshes");
            if (!AssetDatabase.IsValidFolder("Assets/Meshes/Environment"))
                AssetDatabase.CreateFolder("Assets/Meshes", "Environment");
            string meshPath = $"Assets/Meshes/Environment/HorizonApron_{terrain.gameObject.scene.name}.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            return go;
        }

        /// <summary>Punto sobre la orilla del terreno, parametrizado 0..1 en el perímetro (antihorario).</summary>
        private static Vector3 PerimeterPoint(Vector3 origin, Vector3 size, float t)
        {
            float perimeter = 2f * (size.x + size.z);
            float d = Mathf.Repeat(t, 1f) * perimeter;
            if (d < size.x) return new Vector3(origin.x + d, 0f, origin.z);
            d -= size.x;
            if (d < size.z) return new Vector3(origin.x + size.x, 0f, origin.z + d);
            d -= size.z;
            if (d < size.x) return new Vector3(origin.x + size.x - d, 0f, origin.z + size.z);
            d -= size.x;
            return new Vector3(origin.x, 0f, origin.z + size.z - d);
        }

        private static Vector3 PerimeterNormal(Vector3 origin, Vector3 size, float t)
        {
            Vector3 point = PerimeterPoint(origin, size, t);
            Vector3 center = origin + new Vector3(size.x * 0.5f, 0f, size.z * 0.5f);
            Vector3 dir = point - center;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return Vector3.forward;
            // Se empuja en el eje dominante para que el faldón salga ortogonal a cada lado.
            return Mathf.Abs(dir.x) > Mathf.Abs(dir.z) ? new Vector3(Mathf.Sign(dir.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(dir.z));
        }
    }
}
