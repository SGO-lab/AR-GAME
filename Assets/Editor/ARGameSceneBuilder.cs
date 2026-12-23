using System.IO;
using ARGame.WebAR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ARGame.Editor
{
    /// <summary>
    /// Builds the browser-ready AR Game scene, prefabs, materials, overlay UI,
    /// and mobile WebGL settings.
    /// </summary>
    [InitializeOnLoad]
    public static class ARGameSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/ARGameScene.unity";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string MaterialsFolder = "Assets/Materials";
        private const string ReticlePrefabPath = PrefabsFolder + "/ARPlacementReticle.prefab";
        private const string BoardPrefabPath = PrefabsFolder + "/ARGameBoard.prefab";

        static ARGameSceneBuilder()
        {
            if (Application.isBatchMode || File.Exists(ScenePath))
            {
                return;
            }

            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(ScenePath))
                {
                    BuildARGameScene(askToSaveCurrent: true);
                }
            };
        }

        [MenuItem("AR Game/Setup Browser AR Scene")]
        public static void SetupBrowserARSceneMenu()
        {
            BuildARGameScene(askToSaveCurrent: true);
        }

        public static void BuildARGameScene(bool askToSaveCurrent)
        {
            if (askToSaveCurrent && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EnsureFolder("Assets/Scenes");
            EnsureFolder(PrefabsFolder);
            EnsureFolder(MaterialsFolder);

            ConfigureWebGLSettings();

            Material reticleMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_ReticleMat.mat", new Color(0.15f, 0.92f, 0.72f, 1f), unlit: true);
            Material boardBaseMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_BoardBaseMat.mat", new Color(0.10f, 0.14f, 0.22f, 1f), unlit: false);
            Material boardAccentMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_BoardAccentMat.mat", new Color(0.22f, 0.74f, 0.97f, 1f), unlit: false);
            Material centerpieceMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_CenterpieceMat.mat", new Color(0.98f, 0.75f, 0.14f, 1f), unlit: false);

            GameObject reticlePrefab = CreateOrUpdateReticlePrefab(reticleMat);
            GameObject boardPrefab = CreateOrUpdateGameBoardPrefab(boardBaseMat, boardAccentMat, centerpieceMat);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Camera mainCamera = CreateARCamera();
            CreateDirectionalLight();

            GameObject reticleInstance = (GameObject)PrefabUtility.InstantiatePrefab(reticlePrefab, scene);
            GameObject boardInstance = (GameObject)PrefabUtility.InstantiatePrefab(boardPrefab, scene);
            reticleInstance.SetActive(false);
            boardInstance.SetActive(false);

            GameObject sessionManager = new GameObject("ARSessionManager");
            BrowserARSurfaceProvider fallbackProvider = sessionManager.AddComponent<BrowserARSurfaceProvider>();
            AssignObjectRef(fallbackProvider, "targetCamera", mainCamera);

            WebXRHybridSurfaceProvider hybridProvider = sessionManager.AddComponent<WebXRHybridSurfaceProvider>();
            AssignObjectRef(hybridProvider, "fallbackProvider", fallbackProvider);

            QRAnchorTracker qrAnchorTracker = sessionManager.AddComponent<QRAnchorTracker>();
            AssignObjectRef(qrAnchorTracker, "targetCamera", mainCamera);
            AssignObjectRef(qrAnchorTracker, "gameBoardObject", boardInstance);
            AssignObjectRef(qrAnchorTracker, "hybridProvider", hybridProvider);

            ARPlacementController placementController = sessionManager.AddComponent<ARPlacementController>();
            AssignObjectRef(placementController, "surfaceProviderBehaviour", hybridProvider);
            AssignObjectRef(placementController, "reticleObject", reticleInstance);
            AssignObjectRef(placementController, "gameBoardObject", boardInstance);

            CreateEventSystem();
            CreateOverlayUI(placementController, fallbackProvider, hybridProvider);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ARGameSceneBuilder] Browser AR scene created at {ScenePath} and configured for WebGL (WebAR_Mobile template).");
        }

        private static void ConfigureWebGLSettings()
        {
            PlayerSettings.WebGL.template = "PROJECT:WebAR_Mobile";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.memorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 512;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.High);
        }

        private static Camera CreateARCamera()
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 1.5f, -2.5f);
            camGo.transform.rotation = Quaternion.Euler(25f, 0f, 0f);

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 100f;
            cam.fieldOfView = 60f;
            cam.allowHDR = false;

            camGo.AddComponent<AudioListener>();

            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = false;
            urpCam.allowHDROutput = false;
            urpCam.allowXRRendering = true;
            urpCam.renderShadows = false;

#if UNITY_EDITOR
            camGo.AddComponent<EditorCameraPreviewLook>();
#endif
            return cam;
        }

        private static void CreateDirectionalLight()
        {
            GameObject lightGo = new GameObject("Directional Light");
            lightGo.transform.position = new Vector3(0f, 3f, 0f);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1.4f;
            light.shadows = LightShadows.None;

            lightGo.AddComponent<UniversalAdditionalLightData>();
        }

        private static void CreateEventSystem()
        {
            GameObject eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            InputSystemUIInputModule uiModule = eventSystemGo.AddComponent<InputSystemUIInputModule>();
            uiModule.AssignDefaultActions();
        }

        private static void CreateOverlayUI(ARPlacementController placementController, BrowserARSurfaceProvider browserSurfaceProvider, WebXRHybridSurfaceProvider webxrSurfaceProvider)
        {
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            GameObject canvasGo = new GameObject("AROverlayCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            ARStartUIController uiController = canvasGo.AddComponent<ARStartUIController>();

            // Optional QR ?target=... badge at top
            GameObject badgeGo = CreateUIObject("TargetBadge", canvasGo.transform);
            RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 1f);
            badgeRect.anchorMax = new Vector2(0.5f, 1f);
            badgeRect.pivot = new Vector2(0.5f, 1f);
            badgeRect.anchoredPosition = new Vector2(0f, -64f);
            badgeRect.sizeDelta = new Vector2(560f, 70f);
            Image badgeBg = badgeGo.AddComponent<Image>();
            badgeBg.color = new Color(0.06f, 0.09f, 0.16f, 0.82f);

            Text badgeText = CreateLabel("Label", badgeGo.transform, uiFont, "QR Target: -", 28, TextAnchor.MiddleCenter, new Color(0.22f, 0.85f, 0.96f, 1f));
            StretchFull(badgeText.rectTransform);

            // 1. Start Panel (required tap gesture on iOS Safari)
            GameObject startPanel = CreateUIObject("StartPanel", canvasGo.transform);
            StretchFull(startPanel.GetComponent<RectTransform>());
            Image startBackdrop = startPanel.AddComponent<Image>();
            startBackdrop.color = new Color(0.04f, 0.06f, 0.10f, 0.72f);

            GameObject startCard = CreateUIObject("StartCard", startPanel.transform);
            RectTransform cardRect = startCard.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(760f, 440f);
            Image cardBg = startCard.AddComponent<Image>();
            cardBg.color = new Color(0.09f, 0.13f, 0.21f, 0.96f);

            Text titleLabel = CreateLabel("Title", startCard.transform, uiFont, "WebAR Game Ready", 46, TextAnchor.MiddleCenter, Color.white);
            RectTransform titleRect = titleLabel.rectTransform;
            titleRect.anchorMin = new Vector2(0.08f, 0.62f);
            titleRect.anchorMax = new Vector2(0.92f, 0.88f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            Text subtitleLabel = CreateLabel("Subtitle", startCard.transform, uiFont, "Allow camera & motion access to scan a flat surface", 28, TextAnchor.MiddleCenter, new Color(0.75f, 0.82f, 0.90f, 1f));
            RectTransform subRect = subtitleLabel.rectTransform;
            subRect.anchorMin = new Vector2(0.08f, 0.38f);
            subRect.anchorMax = new Vector2(0.92f, 0.60f);
            subRect.offsetMin = Vector2.zero;
            subRect.offsetMax = Vector2.zero;

            Button startButton = CreateButton("StartARButton", startCard.transform, uiFont, "Tap to Start AR", new Vector2(460f, 110f), new Color(0.10f, 0.72f, 0.55f, 1f));
            RectTransform startBtnRect = startButton.GetComponent<RectTransform>();
            startBtnRect.anchorMin = new Vector2(0.5f, 0.18f);
            startBtnRect.anchorMax = new Vector2(0.5f, 0.18f);
            startBtnRect.anchoredPosition = Vector2.zero;

            // 2. Scanning Panel
            GameObject scanningPanel = CreateUIObject("ScanningPanel", canvasGo.transform);
            StretchFull(scanningPanel.GetComponent<RectTransform>());

            GameObject hintPill = CreateUIObject("HintPill", scanningPanel.transform);
            RectTransform hintRect = hintPill.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0.5f, 0f);
            hintRect.anchorMax = new Vector2(0.5f, 0f);
            hintRect.pivot = new Vector2(0.5f, 0f);
            hintRect.anchoredPosition = new Vector2(0f, 96f);
            hintRect.sizeDelta = new Vector2(820f, 116f);
            Image hintBg = hintPill.AddComponent<Image>();
            hintBg.color = new Color(0.05f, 0.08f, 0.14f, 0.82f);

            Text hintText = CreateLabel("HintText", hintPill.transform, uiFont, "Aim at a flat surface and tap to place the game board", 30, TextAnchor.MiddleCenter, Color.white);
            StretchFull(hintText.rectTransform, 24f);
            scanningPanel.SetActive(false);

            // 3. Placed Panel
            GameObject placedPanel = CreateUIObject("PlacedPanel", canvasGo.transform);
            StretchFull(placedPanel.GetComponent<RectTransform>());

            Button repositionButton = CreateButton("RepositionButton", placedPanel.transform, uiFont, "Reposition", new Vector2(300f, 92f), new Color(0.15f, 0.22f, 0.34f, 0.92f));
            RectTransform repoRect = repositionButton.GetComponent<RectTransform>();
            repoRect.anchorMin = new Vector2(0.5f, 0f);
            repoRect.anchorMax = new Vector2(0.5f, 0f);
            repoRect.pivot = new Vector2(0.5f, 0f);
            repoRect.anchoredPosition = new Vector2(0f, 76f);
            placedPanel.SetActive(false);

            AssignObjectRef(uiController, "placementController", placementController);
            AssignObjectRef(uiController, "browserSurfaceProvider", browserSurfaceProvider);
            AssignObjectRef(uiController, "webxrSurfaceProvider", webxrSurfaceProvider);
            AssignObjectRef(uiController, "startPanel", startPanel);
            AssignObjectRef(uiController, "startSubtitleText", subtitleLabel);
            AssignObjectRef(uiController, "startButton", startButton);
            AssignObjectRef(uiController, "scanningPanel", scanningPanel);
            AssignObjectRef(uiController, "scanningHintText", hintText);
            AssignObjectRef(uiController, "placedPanel", placedPanel);
            AssignObjectRef(uiController, "repositionButton", repositionButton);
            AssignObjectRef(uiController, "targetBadgeText", badgeText);
        }

        private static GameObject CreateOrUpdateReticlePrefab(Material reticleMat)
        {
            GameObject root = new GameObject("ARPlacementReticle");

            // Outer flat disc
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ReticleDisc";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.005f, 0f);
            ring.transform.localScale = new Vector3(0.32f, 0.004f, 0.32f);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().sharedMaterial = reticleMat;

            // Center marker dot
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dot.name = "CenterDot";
            dot.transform.SetParent(root.transform, false);
            dot.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            dot.transform.localScale = new Vector3(0.08f, 0.006f, 0.08f);
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.GetComponent<Renderer>().sharedMaterial = reticleMat;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ReticlePrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreateOrUpdateGameBoardPrefab(Material baseMat, Material accentMat, Material centerpieceMat)
        {
            GameObject root = new GameObject("ARGameBoard");

            // Arena base slab (0.8m x 0.8m, bottom aligned to y=0)
            GameObject baseSlab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseSlab.name = "ArenaBase";
            baseSlab.transform.SetParent(root.transform, false);
            baseSlab.transform.localPosition = new Vector3(0f, 0.025f, 0f);
            baseSlab.transform.localScale = new Vector3(0.8f, 0.05f, 0.8f);
            baseSlab.GetComponent<Renderer>().sharedMaterial = baseMat;

            // 4 Corner pillars
            float offset = 0.34f;
            Vector3[] corners =
            {
                new Vector3(-offset, 0.11f, -offset),
                new Vector3( offset, 0.11f, -offset),
                new Vector3(-offset, 0.11f,  offset),
                new Vector3( offset, 0.11f,  offset)
            };

            for (int i = 0; i < corners.Length; i++)
            {
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = $"CornerPillar_{i + 1}";
                pillar.transform.SetParent(root.transform, false);
                pillar.transform.localPosition = corners[i];
                pillar.transform.localScale = new Vector3(0.07f, 0.06f, 0.07f);
                pillar.GetComponent<Renderer>().sharedMaterial = accentMat;
            }

            // Floating centerpiece beacon
            GameObject centerpiece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            centerpiece.name = "Centerpiece";
            centerpiece.transform.SetParent(root.transform, false);
            centerpiece.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            centerpiece.transform.localRotation = Quaternion.Euler(25f, 45f, 25f);
            centerpiece.transform.localScale = new Vector3(0.16f, 0.16f, 0.16f);
            centerpiece.GetComponent<Renderer>().sharedMaterial = centerpieceMat;

            ARGameBoardVisual boardVisual = root.AddComponent<ARGameBoardVisual>();
            AssignObjectRef(boardVisual, "centerpiece", centerpiece.transform);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BoardPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static Material CreateOrUpdateMaterial(string path, Color color, bool unlit)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")
                            ?? Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes;
            foreach (var existing in scenes)
            {
                if (existing.path == scenePath)
                {
                    return;
                }
            }

            var updated = new EditorBuildSettingsScene[scenes.Length + 1];
            updated[0] = new EditorBuildSettingsScene(scenePath, true);
            for (int i = 0; i < scenes.Length; i++)
            {
                updated[i + 1] = scenes[i];
            }
            EditorBuildSettings.scenes = updated;
        }

        private static void AssignObjectRef(Object target, string propertyName, Object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning($"Property '{propertyName}' not found on {target.GetType().Name}.");
            }
        }

        private static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Text CreateLabel(string name, Transform parent, Font font, string text, int fontSize, TextAnchor alignment, Color color)
        {
            GameObject go = CreateUIObject(name, parent);
            Text label = go.AddComponent<Text>();
            label.font = font;
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            return label;
        }

        private static Button CreateButton(string name, Transform parent, Font font, string text, Vector2 size, Color bgColor)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = size;

            Image img = go.AddComponent<Image>();
            img.color = bgColor;

            Button button = go.AddComponent<Button>();
            Text label = CreateLabel("Label", go.transform, font, text, 32, TextAnchor.MiddleCenter, Color.white);
            StretchFull(label.rectTransform);
            return button;
        }

        private static void StretchFull(RectTransform rect, float padding = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string folderName = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(folderName))
            {
                EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, folderName);
            }
        }
    }

    /// <summary>
    /// Ensures GitHub Pages does not run Jekyll on exported WebGL build folders.
    /// </summary>
    public sealed class WebGLGitHubPagesPostprocessor : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.WebGL)
            {
                return;
            }

            string noJekyllPath = Path.Combine(report.summary.outputPath, ".nojekyll");
            if (!File.Exists(noJekyllPath))
            {
                File.WriteAllText(noJekyllPath, string.Empty);
            }
        }
    }
}
