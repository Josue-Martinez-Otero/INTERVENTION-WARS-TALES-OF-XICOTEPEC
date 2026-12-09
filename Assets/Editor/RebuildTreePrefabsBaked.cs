using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// El sistema de arboles del terreno descarta los prefabs cuyo MeshRenderer no esta
// en la RAIZ. Aqui se cuece una malla con el pivote en la base del tronco y se
// reconstruye el prefab con MeshFilter/MeshRenderer en el root.
public static class RebuildTreePrefabsBaked
{
    class Spec { public string prefabName; public string modelPath; public float height; }

    static readonly Spec[] Specs =
    {
        new Spec { prefabName = "Tree_Pine",   modelPath = "Assets/Models/Environment/Pine_LowPoly/Pine_LowPoly.fbx",     height = 16f },
        new Spec { prefabName = "Tree_Oyamel", modelPath = "Assets/Models/Environment/Oyamel_LowPoly/Oyamel_LowPoly.fbx", height = 22f },
    };

    // Devuelve los prefabs de arbol con la malla en la RAIZ, listos para TreePrototype.
    public static List<GameObject> BuildPrefabs(StringBuilder log)
    {
        var prefabs = new List<GameObject>();

        foreach (var s in Specs)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(s.modelPath);
            if (!model) { log.AppendLine("falta " + s.modelPath); prefabs.Add(null); continue; }

            var inst = Object.Instantiate(model);
            var filters = inst.GetComponentsInChildren<MeshFilter>();
            if (filters.Length == 0) { log.AppendLine(s.prefabName + ": sin MeshFilter"); Object.DestroyImmediate(inst); prefabs.Add(null); continue; }
            if (filters.Length > 1) log.AppendLine($"aviso {s.prefabName}: {filters.Length} MeshFilter, se combinan");

            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var mats = new List<Material>();

            foreach (var mf in filters)
            {
                var src = mf.sharedMesh;
                if (!src) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                Matrix4x4 M = mf.transform.localToWorldMatrix;   // el root esta en el origen
                Matrix4x4 N = M.inverse.transpose;

                int baseIdx = verts.Count;
                foreach (var v in src.vertices) verts.Add(M.MultiplyPoint3x4(v));
                foreach (var n in src.normals) normals.Add(N.MultiplyVector(n).normalized);
                foreach (var uv in src.uv) uvs.Add(uv);
                foreach (var t in src.triangles) tris.Add(t + baseIdx);

                if (mr) mats.AddRange(mr.sharedMaterials);
            }
            Object.DestroyImmediate(inst);
            if (verts.Count == 0) { log.AppendLine(s.prefabName + ": malla vacia"); prefabs.Add(null); continue; }

            // pivote a la base del tronco y escala a la altura objetivo
            var b = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) b.Encapsulate(v);
            float scale = s.height / b.size.y;
            float cx = b.center.x, cz = b.center.z;
            for (int i = 0; i < verts.Count; i++)
                verts[i] = new Vector3((verts[i].x - cx) * scale, (verts[i].y - b.min.y) * scale, (verts[i].z - cz) * scale);

            var mesh = new Mesh { name = s.prefabName + "_Mesh" };
            mesh.SetVertices(verts);
            if (normals.Count == verts.Count) mesh.SetNormals(normals);
            if (uvs.Count == verts.Count) mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            string meshPath = "Assets/Models/Environment/" + s.prefabName + "_Mesh.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            var root = new GameObject(s.prefabName);
            var filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = mats.Count > 0 ? mats.ToArray() : new Material[] { null };

            string path = "Assets/Prefabs/Environment/" + s.prefabName + ".prefab";
            AssetDatabase.DeleteAsset(path);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            log.AppendLine($"{s.prefabName}: malla cocida {verts.Count} verts, {tris.Count / 3} tris, altura {s.height} m -> {(saved ? path : "FALLO")}");
            prefabs.Add(saved);
        }
        return prefabs;
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        var prefabs = BuildPrefabs(log);

        // reasignar prototipos manteniendo las instancias ya sembradas
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Level1_FogForest.unity", OpenSceneMode.Single);
        var terrain = Object.FindAnyObjectByType<Terrain>();
        var protos = new List<TreePrototype>();
        foreach (var p in prefabs) if (p) protos.Add(new TreePrototype { prefab = p, bendFactor = 0.2f });
        terrain.terrainData.treePrototypes = protos.ToArray();
        log.AppendLine($"prototipos reasignados: {protos.Count}   instancias: {terrain.terrainData.treeInstanceCount}");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        log.AppendLine("escena guardada");
        return log.ToString();
    }
}
