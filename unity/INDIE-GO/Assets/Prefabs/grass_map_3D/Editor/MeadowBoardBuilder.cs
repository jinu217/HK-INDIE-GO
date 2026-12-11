using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using YutArena.Common;
using YutArena.InGame;
using YutArena.Test;

// Supplies the three meadow tile types to the existing shared board loader.
public static class MeadowBoardBuilder
{
    private const string Source = "Assets/Prefabs/grass_map_3D/초원맵 보드판_OBJ/Meadow_Board_Tiles";
    private const string Output = "Assets/Prefabs/grass_map_3D/Generated/Board";
    private const string DefinitionPath = "Assets/Scripts/InGame/GrasslandMapDefinition.asset";

    [Serializable] private sealed class Entry
    {
        public string name;
        public float[] basecolor_srgb;
        public string basecolor_texture;
        public float metallic;
        public float roughness;
    }
    [Serializable] private sealed class Manifest { public Entry[] materials; }

    [MenuItem("Tools/Meadow/Build board and connect Grass map")]
    public static void BuildAndConnect()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building the meadow board.");
        Scene scene = default;
        try
        {
            EnsureFolder(Output + "/Materials");
            var manifest = JsonUtility.FromJson<Manifest>("{\"materials\":" + File.ReadAllText(Source + "/material_manifest.json") + "}");
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit shader is missing.");
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (Entry entry in manifest.materials.Where(e => !e.name.StartsWith("Guide_", StringComparison.Ordinal)))
            {
                string materialPath = Output + "/Materials/" + entry.name + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(shader) { name = entry.name };
                    AssetDatabase.CreateAsset(material, materialPath);
                }
                Texture2D texture = null;
                if (!string.IsNullOrEmpty(entry.basecolor_texture))
                {
                    string texturePath = Source + "/textures/" + entry.basecolor_texture;
                    var importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
                    if (importer == null) throw new FileNotFoundException(texturePath);
                    importer.textureType = TextureImporterType.Default;
                    importer.sRGBTexture = true;
                    importer.mipmapEnabled = true;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.anisoLevel = 8;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.maxTextureSize = 2048;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                    texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                    if (texture == null) throw new FileNotFoundException(texturePath);
                }
                Color color = texture != null ? Color.white : new Color(entry.basecolor_srgb[0], entry.basecolor_srgb[1], entry.basecolor_srgb[2], 1f);
                material.SetColor("_BaseColor", color);
                material.SetColor("_Color", color);
                material.SetTexture("_BaseMap", texture);
                material.SetTexture("_MainTex", texture);
                material.SetFloat("_Metallic", entry.metallic);
                material.SetFloat("_Smoothness", 1f - entry.roughness);
                material.SetFloat("_Surface", 0f);
                material.SetFloat("_ReceiveShadows", 1f);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
                materials.Add(entry.name, material);
            }

            scene = EditorSceneManager.NewPreviewScene();
            var prefabs = new Dictionary<string, GameObject>();
            foreach (string type in new[] { "Normal", "Corner", "Center" })
            {
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/Tile_" + type + ".obj");
                if (modelAsset == null) throw new FileNotFoundException("Tile_" + type + ".obj is not imported.");
                var root = new GameObject("Grass_" + type);
                SceneManager.MoveGameObjectToScene(root, scene);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, scene);
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string name = slots[i] != null ? slots[i].name.Replace(" (Instance)", "") : "";
                        if (!materials.TryGetValue(name, out Material replacement))
                            throw new InvalidOperationException("Unmapped " + type + " material: " + name);
                        slots[i] = replacement;
                    }
                    renderer.sharedMaterials = slots;
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    renderer.receiveShadows = true;
                }
                prefabs[type] = PrefabUtility.SaveAsPrefabAsset(root, Output + "/Grass_" + type + ".prefab");
                UnityEngine.Object.DestroyImmediate(root);
                if (prefabs[type] == null) throw new IOException("Could not save " + type + " prefab.");
            }

            var definition = AssetDatabase.LoadAssetAtPath<MapDefinition>(DefinitionPath);
            if (definition == null) throw new FileNotFoundException(DefinitionPath);
            definition.startTilePrefab = prefabs["Corner"];
            definition.outerTilePrefab = prefabs["Normal"];
            definition.innerTilePrefab = prefabs["Normal"];
            definition.corner01TilePrefab = prefabs["Corner"];
            definition.corner02TilePrefab = prefabs["Corner"];
            definition.corner03TilePrefab = prefabs["Corner"];
            definition.centerTilePrefab = prefabs["Center"];
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssetIfDirty(definition);
            File.WriteAllText("Temp/MeadowBoardBuild.txt", "OK\nThree tile prefabs connected to all seven Grassland slots.\nMaterials: " + materials.Count + "\nShared anchors, camera and Basic map unchanged.\n");
            Debug.Log("Meadow board connected: 24 normal tiles, 4 corners and 1 center.");
        }
        catch (Exception exception)
        {
            File.WriteAllText("Temp/MeadowBoardBuild.txt", "FAILED\n" + exception);
            Debug.LogException(exception);
        }
        finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
    }

    [MenuItem("Tools/Meadow/Verify board and render preview")]
    public static void VerifyAndRender()
    {
        Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/InGameScene.unity");
        Scene active = SceneManager.GetActiveScene();
        RenderTexture target = null;
        Texture2D image = null;
        try
        {
            Camera camera = FindInScene<Camera>(scene).First(c => c.CompareTag("MainCamera"));
            Transform layout = FindInScene<Transform>(scene).First(t => t.name == "CommonBoardLayout");
            var manager = FindInScene<MapManager>(scene).First();
            var throwManager = FindInScene<YutThrowManager>(scene).First();
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root != camera.gameObject && root != layout.root.gameObject) root.SetActive(false);
            manager.gameObject.SetActive(true);
            var background = new GameObject("Preview_Background_Root");
            SceneManager.MoveGameObjectToScene(background, scene);
            var serialized = new SerializedObject(manager);
            serialized.FindProperty("backgroundRoot").objectReferenceValue = background.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!manager.LoadMap(new GameStartSettings { mapType = MapType.Grassland }))
                throw new InvalidOperationException("Grassland did not load.");

            var anchors = layout.GetComponentsInChildren<BoardTileAnchor>(true);
            if (anchors.Length != 29) throw new InvalidOperationException("Expected 29 shared anchors.");
            var counts = new Dictionary<string, int> { ["Grass_Normal"] = 0, ["Grass_Corner"] = 0, ["Grass_Center"] = 0 };
            foreach (var anchor in anchors)
            {
                var visual = anchor.GetComponentsInChildren<MeshRenderer>(true).Single();
                string tileName = visual.transform.parent.parent.name;
                if (!counts.ContainsKey(tileName)) throw new InvalidOperationException("Unexpected tile: " + tileName);
                counts[tileName]++;
                if (visual.sharedMaterials.Any(m => m == null || m.shader.name != "Universal Render Pipeline/Lit" || !AssetDatabase.GetAssetPath(m).StartsWith(Output + "/Materials/", StringComparison.Ordinal)))
                    throw new InvalidOperationException("Missing or incorrect materials at " + anchor.TileId);
                Transform pivot = visual.transform.parent.parent.GetComponentsInChildren<Transform>(true).Single(t => t.name == "PieceAnchor");
                if (pivot == null || !manager.TryGetPiecePosition(anchor.TileId, out Vector3 position) || (position - pivot.position).sqrMagnitude > 0.000001f)
                    throw new InvalidOperationException("Piece position is not connected at " + anchor.TileId);
            }
            if (counts["Grass_Normal"] != 24 || counts["Grass_Corner"] != 4 || counts["Grass_Center"] != 1)
                throw new InvalidOperationException("Incorrect tile counts.");

            camera.scene = scene;
            camera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(scene);
            camera.enabled = false;
            camera.aspect = 16f / 9f;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            target = new RenderTexture(1672, 941, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            target.Create();
            image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            Render(camera, target, image, "Temp/MeadowBoardPreview.png");

            // Exercise the existing throw-time fade against the actual spawned tile hierarchy.
            var fadeSettings = new SerializedObject(throwManager);
            fadeSettings.FindProperty("boardTileRoot").objectReferenceValue = layout;
            fadeSettings.ApplyModifiedPropertiesWithoutUndo();
            typeof(YutThrowManager).GetMethod("FadeBoardTiles", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(throwManager, null);
            float alpha = fadeSettings.FindProperty("throwingTileAlpha").floatValue;
            int faded = 0;
            foreach (var anchor in anchors)
            {
                bool shouldFade = anchor.TileId == BoardTileId.Center || anchor.TileId.ToString().StartsWith("Inner", StringComparison.Ordinal);
                foreach (var material in anchor.GetComponentInChildren<MeshRenderer>().sharedMaterials)
                {
                    bool transparent = material.GetFloat("_Surface") == 1f && Mathf.Approximately(material.GetColor("_BaseColor").a, alpha);
                    if (transparent != shouldFade) throw new InvalidOperationException("Incorrect throw fade at " + anchor.TileId);
                }
                if (shouldFade) faded++;
            }
            Render(camera, target, image, "Temp/MeadowBoardFadePreview.png");
            // Dispose preview-only fade copies without the play-mode Destroy queue.
            var originals = (Dictionary<Renderer, Material[]>)typeof(YutThrowManager).GetField("originalTileMaterials", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(throwManager);
            foreach (var pair in originals) pair.Key.sharedMaterials = pair.Value;
            originals.Clear();
            var temporary = (List<Material>)typeof(YutThrowManager).GetField("temporaryTileMaterials", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(throwManager);
            foreach (Material material in temporary) UnityEngine.Object.DestroyImmediate(material);
            temporary.Clear();
            File.WriteAllText("Temp/MeadowBoardVerify.txt", "OK\nMapManager.LoadMap(Grassland): True\nNormal: 24\nCorner: 4\nCenter: 1\nPiece positions: 29\nThrow fade: " + faded + " tiles, alpha " + alpha + "\nAll board materials mapped to meadow materials.\n");
            Debug.Log("Meadow board verified: 29 tiles, 29 piece positions and 9 throw-fade tiles.");
        }
        catch (Exception exception)
        {
            File.WriteAllText("Temp/MeadowBoardVerify.txt", "FAILED\n" + exception);
            Debug.LogException(exception);
        }
        finally
        {
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            EditorSceneManager.ClosePreviewScene(scene);
            if (active.IsValid() && active.isLoaded && SceneManager.GetActiveScene() != active) SceneManager.SetActiveScene(active);
        }
    }

    private static void Render(Camera camera, RenderTexture target, Texture2D image, string path)
    {
        RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
        RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
        RenderTexture previous = RenderTexture.active;
        try
        {
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally { RenderTexture.active = previous; }
    }

    private static T[] FindInScene<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
