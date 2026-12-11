using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using YutArena.Common;
using YutArena.InGame;

// Rebuilds only the meadow environment. Shared cameras, anchors and tile assets are preserved.
public static class MeadowEnvironmentBuilder
{
    private const string Root = "Assets/Prefabs/grass_map_3D";
    private const string Source = Root + "/초원맵 리뉴얼_OBJ";
    private const string Output = Root + "/Generated";
    private const string PrefabPath = Output + "/Grassland_Environment.prefab";
    private const string DefinitionPath = "Assets/Scripts/InGame/GrasslandMapDefinition.asset";
    private const string ScenePath = "Assets/Scenes/InGameScene.unity";

    [Serializable] private sealed class Entry
    {
        public string name;
        public float[] basecolor_srgb;
        public string basecolor_texture;
        public float metallic;
        public float roughness;
    }
    [Serializable] private sealed class Manifest { public Entry[] materials; }

    [MenuItem("Tools/Meadow/Build environment and connect Grass map")]
    public static void BuildAndConnect()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before building the meadow environment.");
        Scene scene = default;
        try
        {
            EnsureFolder(Output);
            EnsureFolder(Output + "/Materials");
            var manifest = JsonUtility.FromJson<Manifest>("{\"materials\":" + File.ReadAllText(Source + "/material_manifest.json") + "}");
            var materials = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (Entry entry in manifest.materials)
            {
                Material material = GetMaterial(Output + "/Materials/" + entry.name + ".mat", "Universal Render Pipeline/Lit");
                Texture2D texture = null;
                if (!string.IsNullOrEmpty(entry.basecolor_texture))
                    texture = PrepareTexture(Source + "/textures/" + entry.basecolor_texture, false);
                Color color = texture != null ? Color.white : new Color(entry.basecolor_srgb[0], entry.basecolor_srgb[1], entry.basecolor_srgb[2], entry.basecolor_srgb[3]);
                material.SetColor("_BaseColor", color);
                material.SetColor("_Color", color);
                material.SetTexture("_BaseMap", texture);
                material.SetTexture("_MainTex", texture);
                material.SetFloat("_Metallic", entry.metallic);
                material.SetFloat("_Smoothness", 1f - entry.roughness);
                material.SetFloat("_Surface", 0f);
                material.DisableKeyword("_RECEIVE_SHADOWS_ON");
                material.SetFloat("_ReceiveShadows", 1f);
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
                materials.Add(entry.name, material);
            }

            Material backdropMaterial = GetMaterial(Output + "/Materials/Distant_Valley_Unlit.mat", "Universal Render Pipeline/Unlit");
            Texture2D backdropTexture = PrepareTexture(Source + "/Distant_Valley.png", true);
            backdropMaterial.SetTexture("_BaseMap", backdropTexture);
            backdropMaterial.SetColor("_BaseColor", Color.white);
            backdropMaterial.SetFloat("_Cull", (float)CullMode.Off);
            EditorUtility.SetDirty(backdropMaterial);
            AssetDatabase.SaveAssetIfDirty(backdropMaterial);

            scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Grassland_Environment");
            SceneManager.MoveGameObjectToScene(root, scene);
            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Source + "/Meadow_Map.obj");
            if (modelAsset == null) throw new FileNotFoundException("Meadow_Map.obj is not imported.");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, scene);
            model.name = "Meadow_Terrain_And_Flora";
            model.transform.SetParent(root.transform, false);
            model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            model.transform.localScale = Vector3.one * 2f;
            int materialSlots = 0;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    string name = slots[i] != null ? slots[i].name.Replace(" (Instance)", "") : "";
                    if (!materials.TryGetValue(name, out Material replacement))
                        throw new InvalidOperationException("Unmapped meadow material: " + name);
                    slots[i] = replacement;
                    materialSlots++;
                }
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            // Match the existing shared InGameScene camera without modifying it.
            Scene cameraScene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                Camera camera = FindInScene<Camera>(cameraScene).First(c => c.CompareTag("MainCamera"));
                var backdrop = GameObject.CreatePrimitive(PrimitiveType.Quad);
                SceneManager.MoveGameObjectToScene(backdrop, scene);
                backdrop.name = "Distant_Valley_Backdrop";
                backdrop.transform.SetParent(root.transform, false);
                float distance = 65f;
                float height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.035f;
                backdrop.transform.SetPositionAndRotation(camera.transform.position + camera.transform.forward * distance, camera.transform.rotation);
                backdrop.transform.localScale = new Vector3(height * (16f / 9f), height, 1f);
                UnityEngine.Object.DestroyImmediate(backdrop.GetComponent<Collider>());
                var renderer = backdrop.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = backdropMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            finally { EditorSceneManager.ClosePreviewScene(cameraScene); }

            CreateLight(root.transform, "Sunlight", new Vector3(50f, 135f, 0f), new Color(1f, 0.985f, 0.95f), 0.95f, true);
            CreateLight(root.transform, "Camera_Side_Fill", new Vector3(45f, -25f, 0f), new Color(0.94f, 0.97f, 1f), 0.24f, false);
            CreateLight(root.transform, "Sky_Bounce", new Vector3(78f, -140f, 0f), Color.white, 0.13f, false);
            string profilePath = Output + "/Meadow_Volume_Profile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            if (!profile.TryGet(out Tonemapping tone))
            {
                tone = profile.Add<Tonemapping>(true);
                AssetDatabase.AddObjectToAsset(tone, profile);
            }
            tone.mode.Override(TonemappingMode.None);
            EditorUtility.SetDirty(tone);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            var volumeObject = new GameObject("Meadow_Global_Volume");
            volumeObject.transform.SetParent(root.transform, false);
            Volume volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = profile;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            var definition = AssetDatabase.LoadAssetAtPath<MapDefinition>(DefinitionPath);
            if (prefab == null || definition == null) throw new InvalidOperationException("Cannot save or connect meadow environment.");
            definition.backgroundPrefab = prefab;
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssetIfDirty(definition);
            File.WriteAllText("Temp/MeadowEnvironmentBuild.txt", $"OK\nPrefab: {PrefabPath}\nMapped material slots: {materialSlots}\nMaterials: {materials.Count}\nCamera and board assets unchanged.\n");
            Debug.Log("Meadow environment connected: " + PrefabPath + " | " + materials.Count + " materials.");
        }
        catch (Exception exception)
        {
            File.WriteAllText("Temp/MeadowEnvironmentBuild.txt", "FAILED\n" + exception);
            Debug.LogException(exception);
        }
        finally { if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene); }
    }

    [MenuItem("Tools/Meadow/Render environment preview")]
    public static void RenderPreview()
    {
        Scene scene = EditorSceneManager.OpenPreviewScene(ScenePath);
        var active = SceneManager.GetActiveScene();
        RenderTexture target = null;
        Texture2D image = null;
        try
        {
            Camera camera = FindInScene<Camera>(scene).First(c => c.CompareTag("MainCamera"));
            Transform layout = FindInScene<Transform>(scene).First(t => t.name == "CommonBoardLayout");
            var manager = FindInScene<MapManager>(scene).First();
            // Keep the existing camera and anchors, and suppress unrelated gameplay/UI in this isolated preview.
            foreach (GameObject item in scene.GetRootGameObjects())
                if (item != camera.gameObject && item != layout.root.gameObject) item.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var environment = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            if (environment == null) throw new InvalidOperationException("Build the meadow environment first.");
            camera.scene = scene;
            camera.overrideSceneCullingMask = EditorSceneManager.GetSceneCullingMask(scene);
            camera.enabled = false;
            camera.aspect = 16f / 9f;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            target = new RenderTexture(1672, 941, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Meadow preview" };
            target.Create();
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes("Temp/MeadowEnvironmentPreview.png", image.EncodeToPNG());

            // Exercise the same loader used after selecting Grassland in the lobby, with an isolated background root.
            manager.gameObject.SetActive(true);
            var previewRoot = new GameObject("Preview_Background_Root");
            SceneManager.MoveGameObjectToScene(previewRoot, scene);
            var serialized = new SerializedObject(manager);
            serialized.FindProperty("backgroundRoot").objectReferenceValue = previewRoot.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            UnityEngine.Object.DestroyImmediate(environment);
            bool loaded = manager.LoadMap(new GameStartSettings { mapType = MapType.Grassland });
            if (!loaded) throw new InvalidOperationException("MapManager could not load Grassland.");
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes("Temp/MeadowMapLoaderPreview.png", image.EncodeToPNG());
            File.WriteAllText("Temp/MeadowEnvironmentPreview.txt", "OK\nMapManager.LoadMap(Grassland): True\nCamera: " + camera.transform.position + " / " + camera.transform.eulerAngles + "\nRenderer: " + data.scriptableRenderer.GetType().Name + "\nMaterials: " + previewRoot.GetComponentsInChildren<Renderer>(true).Sum(r => r.sharedMaterials.Length));
            Debug.Log("Meadow preview rendered; Grassland MapManager load succeeded.");
        }
        catch (Exception exception)
        {
            File.WriteAllText("Temp/MeadowEnvironmentPreview.txt", "FAILED\n" + exception);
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

    private static T[] FindInScene<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static Material GetMaterial(string path, string shaderName)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) throw new InvalidOperationException("Shader missing: " + shaderName);
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    private static Texture2D PrepareTexture(string path, bool backdrop)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new FileNotFoundException("Texture missing: " + path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = backdrop ? 1 : 8;
        importer.wrapMode = backdrop ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void CreateLight(Transform parent, string name, Vector3 rotation, Color color, float intensity, bool shadows)
    {
        var item = new GameObject(name);
        item.transform.SetParent(parent, false);
        item.transform.localRotation = Quaternion.Euler(rotation);
        Light light = item.AddComponent<Light>();
        light.type = LightType.Directional;
        light.lightmapBakeType = LightmapBakeType.Realtime;
        light.color = color;
        light.intensity = intensity;
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        light.shadowStrength = 0.65f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.4f;
        light.shadowNearPlane = 0.2f;
        item.AddComponent<UniversalAdditionalLightData>().softShadowQuality = SoftShadowQuality.High;
    }
}
