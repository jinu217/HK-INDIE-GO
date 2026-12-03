#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Select any delivered OBJ in the Project window, then run the Tools menu.
// Uses the 3 origin-centered tile assets to retain an independent pivot per tile.
public static class MeadowBoardAssembler
{
    [Serializable] private class Slot
    {
        public string id;
        public string type;
        public string obj_file;
        public float[] position;
        public float rotation_y;
    }
    [Serializable] private class Layout { public Slot[] slots; }
    [Serializable] private class MatSpec
    {
        public string name;
        public float[] basecolor_srgb;
        public float metallic;
        public float roughness;
        public string basecolor_texture;
    }
    [Serializable] private class Materials { public MatSpec[] materials; }

    [MenuItem("Tools/Meadow Board/Create editable board prefabs")]
    public static void Build()
    {
        string selected = AssetDatabase.GetAssetPath(Selection.activeObject);
        string root = Path.GetDirectoryName(selected);
        if (string.IsNullOrEmpty(root)) { ShowSelectionHelp(); return; }
        root = root.Replace('\\', '/');
        if (!File.Exists(root + "/board_layout.json") || !File.Exists(root + "/Tile_Normal.obj"))
        { ShowSelectionHelp(); return; }
        var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(root + "/board_layout.json"));
        if (layout == null || layout.slots == null || layout.slots.Length != 29)
            throw new InvalidDataException("Expected 29 tile slots in board_layout.json.");
        var specs = JsonUtility.FromJson<Materials>("{\"materials\":" + File.ReadAllText(root + "/material_manifest.json") + "}");
        var sourceModels = new Dictionary<string, GameObject>();
        foreach (string type in new[] { "Normal", "Corner", "Center" })
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(root + "/Tile_" + type + ".obj");
            if (model == null) throw new FileNotFoundException("Tile_" + type + ".obj is not imported.");
            sourceModels[type] = model;
        }
        var guideModel = AssetDatabase.LoadAssetAtPath<GameObject>(root + "/Board_Placement_Guide.obj");
        if (guideModel == null) throw new FileNotFoundException("Board_Placement_Guide.obj is not imported.");
        string shaderName = GraphicsSettings.currentRenderPipeline == null ? "Standard" :
            GraphicsSettings.currentRenderPipeline.GetType().Name.Contains("HDRender") ? "HDRP/Lit" : "Universal Render Pipeline/Lit";
        var shader = Shader.Find(shaderName);
        if (shader == null) throw new InvalidOperationException("Required shader not found: " + shaderName);
        string output = AssetDatabase.GenerateUniqueAssetPath(root + "/Generated_MeadowBoard");
        AssetDatabase.CreateFolder(root, Path.GetFileName(output));
        AssetDatabase.CreateFolder(output, "Materials");
        var materials = new Dictionary<string, Material>();
        foreach (MatSpec spec in specs.materials)
        {
            var mat = new Material(shader) { name = spec.name };
            Color color = new Color(spec.basecolor_srgb[0], spec.basecolor_srgb[1], spec.basecolor_srgb[2], 1f);
            Texture2D texture = null;
            if (!string.IsNullOrEmpty(spec.basecolor_texture))
            {
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>(root + "/textures/" + spec.basecolor_texture);
                if (texture == null) throw new FileNotFoundException(spec.basecolor_texture);
                color = Color.white;
            }
            foreach (string property in new[] { "_BaseColor", "_Color" })
                if (mat.HasProperty(property)) mat.SetColor(property, color);
            foreach (string property in new[] { "_BaseColorMap", "_BaseMap", "_MainTex" })
                if (mat.HasProperty(property)) mat.SetTexture(property, texture);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", spec.metallic);
            foreach (string property in new[] { "_Smoothness", "_Glossiness" })
                if (mat.HasProperty(property)) mat.SetFloat(property, 1f - spec.roughness);
            AssetDatabase.CreateAsset(mat, output + "/Materials/" + spec.name + ".mat");
            materials[spec.name] = mat;
        }

        // Also provide three conveniently colored individual prefabs.
        var tiles = new Dictionary<string, GameObject>();
        foreach (var pair in sourceModels)
        {
            GameObject temporary = (GameObject)PrefabUtility.InstantiatePrefab(pair.Value);
            try
            {
                temporary.name = "Tile_" + pair.Key;
                AssignMaterials(temporary, materials);
                temporary.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                temporary.transform.localScale = Vector3.one;
                tiles[pair.Key] = PrefabUtility.SaveAsPrefabAsset(temporary, output + "/Tile_" + pair.Key + ".prefab");
            }
            finally { UnityEngine.Object.DestroyImmediate(temporary); }
        }
        var board = new GameObject("MeadowBoard_Editable_29Tiles");
        GameObject clean = null;
        try
        {
            foreach (Slot slot in layout.slots)
            {
                var tile = (GameObject)PrefabUtility.InstantiatePrefab(tiles[slot.type]);
                tile.transform.SetParent(board.transform, false);
                tile.name = slot.id + "_" + slot.type;
                tile.transform.localPosition = new Vector3(slot.position[0], slot.position[1], slot.position[2]);
                tile.transform.localRotation = Quaternion.Euler(0, slot.rotation_y, 0);
                tile.transform.localScale = Vector3.one;
            }
            clean = PrefabUtility.SaveAsPrefabAsset(board, output + "/MeadowBoard_Editable.prefab");
            var guides = (GameObject)PrefabUtility.InstantiatePrefab(guideModel);
            guides.name = "Placement_Guide_EDITOR_ONLY";
            guides.transform.SetParent(board.transform, false);
            guides.transform.localPosition = Vector3.zero;
            guides.transform.localRotation = Quaternion.identity;
            guides.transform.localScale = Vector3.one;
            AssignMaterials(guides, materials);
            foreach (Transform t in guides.GetComponentsInChildren<Transform>(true)) t.gameObject.tag = "EditorOnly";
            PrefabUtility.SaveAsPrefabAsset(board, output + "/MeadowBoard_Editable_WithGuides.prefab");
        }
        finally { UnityEngine.Object.DestroyImmediate(board); }
        AssetDatabase.SaveAssets();
        Selection.activeObject = clean;
        EditorGUIUtility.PingObject(clean);
        Debug.Log("Created 29 independent tile pivots, 3 individual tile prefabs, and clean/guided board prefabs in " + output);
    }
    private static void AssignMaterials(GameObject go, Dictionary<string, Material> materials)
    {
        foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
        {
            var assigned = renderer.sharedMaterials;
            for (int i = 0; i < assigned.Length; i++)
            {
                string name = assigned[i] == null ? "" : assigned[i].name.Replace(" (Instance)", "");
                Material material;
                if (materials.TryGetValue(name, out material)) assigned[i] = material;
                else Debug.LogWarning("Material not mapped: " + name + " on " + renderer.name);
            }
            renderer.sharedMaterials = assigned;
        }
    }
    private static void ShowSelectionHelp()
    {
        EditorUtility.DisplayDialog("Meadow Board", "Select a supplied OBJ in the same folder as board_layout.json, material_manifest.json and textures.", "OK");
    }
}
#endif
