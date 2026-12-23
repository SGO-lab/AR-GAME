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
    /// Builds the browser-ready AR Sci-Fi Turret Shooter scene, ship target prefab,
    /// camera-mounted turret rig, cockpit HUD sprites, and mobile WebGL settings.
    /// </summary>
    [InitializeOnLoad]
    public static class ARGameSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/ARGameScene.unity";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string MaterialsFolder = "Assets/Materials";
        private const string SpritesFolder = "Assets/Sprites";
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
            EnsureFolder(SpritesFolder);

            ConfigureWebGLSettings();

            // Materials (URP Unlit/Lit, zero shadows for smooth mobile WebGL)
            Material reticleMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_ReticleMat.mat", new Color(0.15f, 0.92f, 0.72f, 1f), unlit: true);
            Material shipHullMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_ShipHullMat.mat", new Color(0.14f, 0.16f, 0.21f, 1f), unlit: false);
            Material shipTrimMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_ShipTrimMat.mat", new Color(0.28f, 0.31f, 0.38f, 1f), unlit: false);
            Material weakPointMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_WeakPointMat.mat", new Color(1.00f, 0.24f, 0.14f, 1f), unlit: true);
            Material debrisMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_DebrisMat.mat", new Color(0.26f, 0.22f, 0.19f, 1f), unlit: false);
            Material explosionMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_ExplosionMat.mat", new Color(1.00f, 0.65f, 0.18f, 1f), unlit: true);
            Material turretBodyMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_TurretBodyMat.mat", new Color(0.18f, 0.20f, 0.24f, 1f), unlit: false);
            Material turretYellowMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_TurretYellowMat.mat", new Color(0.86f, 0.64f, 0.16f, 1f), unlit: false);
            Material turretCoreMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_TurretCoreMat.mat", new Color(0.20f, 0.88f, 1.00f, 1f), unlit: true);
            Material laserMat = CreateOrUpdateMaterial(MaterialsFolder + "/AR_LaserBeamMat.mat", new Color(0.65f, 0.94f, 1.00f, 1f), unlit: true);

            // Procedural UI Sprites
            Sprite whiteSprite = CreateOrUpdateWhiteSprite(SpritesFolder + "/AR_WhitePixel.png");
            Sprite triangleReticleSprite = CreateOrUpdateTriangleReticleSprite(SpritesFolder + "/AR_ReticleTriangle.png");
            Sprite cockpitSprite = CreateOrUpdateCockpitOverlaySprite(SpritesFolder + "/AR_CockpitFrame.png");

            GameObject reticlePrefab = CreateOrUpdateReticlePrefab(reticleMat);
            GameObject boardPrefab = CreateOrUpdateCapitalShipBoardPrefab(shipHullMat, shipTrimMat, weakPointMat, debrisMat, explosionMat, turretCoreMat);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Camera mainCamera = CreateARCamera();
            CreateDirectionalLight();

            // Camera-mounted heavy energy turret (bottom-right cockpit view)
            CreateTurretRig(mainCamera.transform, turretBodyMat, turretYellowMat, turretCoreMat, laserMat,
                out Transform turretRoot, out Transform muzzlePoint, out LineRenderer laserBeam, out GameObject muzzleFlash);

            GameObject reticleInstance = (GameObject)PrefabUtility.InstantiatePrefab(reticlePrefab, scene);
            GameObject boardInstance = (GameObject)PrefabUtility.InstantiatePrefab(boardPrefab, scene);
            reticleInstance.SetActive(false);
            boardInstance.SetActive(false);
            ARTargetShip targetShip = boardInstance.GetComponent<ARTargetShip>();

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
            AssignObjectRef(qrAnchorTracker, "placementController", placementController);

            ARTurretShooterController shooterController = sessionManager.AddComponent<ARTurretShooterController>();
            AssignObjectRef(shooterController, "targetCamera", mainCamera);
            AssignObjectRef(shooterController, "placementController", placementController);
            AssignObjectRef(shooterController, "gameBoardObject", boardInstance);
            AssignObjectRef(shooterController, "targetShip", targetShip);
            AssignObjectRef(shooterController, "turretRoot", turretRoot);
            AssignObjectRef(shooterController, "muzzlePoint", muzzlePoint);
            AssignObjectRef(shooterController, "laserBeam", laserBeam);
            AssignObjectRef(shooterController, "muzzleFlash", muzzleFlash);

            CreateEventSystem();
            CreateOverlayUI(placementController, fallbackProvider, hybridProvider, shooterController,
                whiteSprite, triangleReticleSprite, cockpitSprite);

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[ARGameSceneBuilder] AR Sci-Fi Turret Shooter scene built at {ScenePath}.");
        }

        private static void ConfigureWebGLSettings()
        {
            PlayerSettings.WebGL.template = "PROJECT:WebAR_Mobile";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 512;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.High);
        }

        private static Camera CreateARCamera()
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 1.35f, -2.1f);
            camGo.transform.rotation = Quaternion.Euler(14f, 0f, 0f);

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
            lightGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.94f, 0.86f, 1f);
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            lightGo.AddComponent<UniversalAdditionalLightData>();
        }

        private static void CreateTurretRig(
            Transform cameraTransform,
            Material bodyMat,
            Material yellowMat,
            Material coreMat,
            Material laserMat,
            out Transform turretRoot,
            out Transform muzzlePoint,
            out LineRenderer laserBeam,
            out GameObject muzzleFlash)
        {
            GameObject root = new GameObject("TurretRig");
            root.transform.SetParent(cameraTransform, false);
            root.transform.localPosition = new Vector3(0.24f, -0.24f, 0.56f);
            root.transform.localRotation = Quaternion.Euler(-4f, -11f, 0f);

            GameObject housing = CreatePrimitiveNoCollider(PrimitiveType.Cube, "TurretHousing", root.transform,
                new Vector3(0f, -0.02f, 0f), new Vector3(0.14f, 0.11f, 0.28f), Quaternion.identity, bodyMat);
            housing.transform.localRotation = Quaternion.identity;

            CreatePrimitiveNoCollider(PrimitiveType.Cube, "HazardSidePlate", root.transform,
                new Vector3(-0.072f, 0.005f, 0.02f), new Vector3(0.02f, 0.07f, 0.22f), Quaternion.identity, yellowMat);

            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "CannonBarrel", root.transform,
                new Vector3(-0.01f, 0.02f, 0.22f), new Vector3(0.05f, 0.16f, 0.05f), Quaternion.Euler(90f, 0f, 0f), bodyMat);

            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "EnergyCoreRing", root.transform,
                new Vector3(0.025f, 0.02f, -0.09f), new Vector3(0.09f, 0.015f, 0.09f), Quaternion.Euler(90f, 0f, 0f), coreMat);

            GameObject muzzleGo = new GameObject("MuzzlePoint");
            muzzleGo.transform.SetParent(root.transform, false);
            muzzleGo.transform.localPosition = new Vector3(-0.01f, 0.02f, 0.39f);

            GameObject flashGo = CreatePrimitiveNoCollider(PrimitiveType.Sphere, "MuzzleFlash", muzzleGo.transform,
                Vector3.zero, Vector3.one * 0.08f, Quaternion.identity, coreMat);
            flashGo.SetActive(false);

            GameObject beamGo = new GameObject("LaserBeam");
            beamGo.transform.SetParent(root.transform, false);
            LineRenderer lr = beamGo.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.startWidth = 0.032f;
            lr.endWidth = 0.018f;
            lr.useWorldSpace = true;
            lr.sharedMaterial = laserMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;

            root.SetActive(false);
            turretRoot = root.transform;
            muzzlePoint = muzzleGo.transform;
            laserBeam = lr;
            muzzleFlash = flashGo;
        }

        private static GameObject CreateOrUpdateCapitalShipBoardPrefab(
            Material hullMat,
            Material trimMat,
            Material weakPointMat,
            Material debrisMat,
            Material explosionMat,
            Material engineGlowMat)
        {
            GameObject root = new GameObject("ARGameBoard");

            // Ship body hovers cleanly above the anchor point
            GameObject shipBody = new GameObject("CapitalShipBody");
            shipBody.transform.SetParent(root.transform, false);
            shipBody.transform.localPosition = new Vector3(0f, 0.55f, 0f);

            // Main armored hull (with Collider so raycasts hit it)
            GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hull.name = "ShipHull";
            hull.transform.SetParent(shipBody.transform, false);
            hull.transform.localPosition = Vector3.zero;
            hull.transform.localScale = new Vector3(1.15f, 0.24f, 0.42f);
            hull.GetComponent<Renderer>().sharedMaterial = hullMat;

            // Angled prow / nose armor
            GameObject prow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prow.name = "ShipProw";
            prow.transform.SetParent(shipBody.transform, false);
            prow.transform.localPosition = new Vector3(0.54f, 0.02f, 0f);
            prow.transform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            prow.transform.localScale = new Vector3(0.45f, 0.16f, 0.30f);
            prow.GetComponent<Renderer>().sharedMaterial = hullMat;

            // Command bridge deck
            GameObject bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bridge.name = "ShipBridge";
            bridge.transform.SetParent(shipBody.transform, false);
            bridge.transform.localPosition = new Vector3(-0.24f, 0.18f, 0f);
            bridge.transform.localScale = new Vector3(0.36f, 0.14f, 0.22f);
            bridge.GetComponent<Renderer>().sharedMaterial = trimMat;

            // Rear thruster pods
            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "ThrusterLeft", shipBody.transform,
                new Vector3(-0.62f, 0f, 0.14f), new Vector3(0.11f, 0.08f, 0.11f), Quaternion.Euler(0f, 0f, 90f), engineGlowMat);
            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "ThrusterRight", shipBody.transform,
                new Vector3(-0.62f, 0f, -0.14f), new Vector3(0.11f, 0.08f, 0.11f), Quaternion.Euler(0f, 0f, 90f), engineGlowMat);

            // 3 glowing weak points facing player (named WeakPoint_* for 2.6x bonus damage)
            Vector3[] wpPositions =
            {
                new Vector3(0.16f, 0.02f, -0.22f),
                new Vector3(-0.26f, 0.20f, -0.12f),
                new Vector3(0.48f, -0.02f, -0.16f)
            };
            for (int i = 0; i < wpPositions.Length; i++)
            {
                GameObject wp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                wp.name = $"WeakPoint_{i + 1}";
                wp.transform.SetParent(shipBody.transform, false);
                wp.transform.localPosition = wpPositions[i];
                wp.transform.localScale = Vector3.one * 0.13f;
                wp.GetComponent<Renderer>().sharedMaterial = weakPointMat;
            }

            // Orbiting debris ring
            GameObject debrisRing = new GameObject("DebrisRing");
            debrisRing.transform.SetParent(root.transform, false);
            debrisRing.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                float radius = 0.85f + (i % 2) * 0.22f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, ((i % 3) - 1) * 0.16f, Mathf.Sin(angle) * radius * 0.55f);
                CreatePrimitiveNoCollider(PrimitiveType.Cube, $"Debris_{i + 1}", debrisRing.transform,
                    pos, Vector3.one * (0.06f + (i % 3) * 0.025f),
                    Quaternion.Euler(i * 27f, i * 43f, i * 19f), debrisMat);
            }

            // Lightweight explosion flash sphere
            GameObject flash = CreatePrimitiveNoCollider(PrimitiveType.Sphere, "ExplosionFlash", root.transform,
                new Vector3(0f, 0.55f, 0f), Vector3.one * 0.25f, Quaternion.identity, explosionMat);
            flash.SetActive(false);

            ARTargetShip targetShip = root.AddComponent<ARTargetShip>();
            AssignObjectRef(targetShip, "shipBody", shipBody.transform);
            AssignObjectRef(targetShip, "debrisRing", debrisRing.transform);
            AssignObjectRef(targetShip, "explosionFlash", flash);

            SerializedObject so = new SerializedObject(targetShip);
            SerializedProperty renderersProp = so.FindProperty("flashRenderers");
            renderersProp.arraySize = 3;
            renderersProp.GetArrayElementAtIndex(0).objectReferenceValue = hull.GetComponent<Renderer>();
            renderersProp.GetArrayElementAtIndex(1).objectReferenceValue = prow.GetComponent<Renderer>();
            renderersProp.GetArrayElementAtIndex(2).objectReferenceValue = bridge.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BoardPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreateOrUpdateReticlePrefab(Material reticleMat)
        {
            GameObject root = new GameObject("ARPlacementReticle");

            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "ReticleDisc", root.transform,
                new Vector3(0f, 0.005f, 0f), new Vector3(0.32f, 0.004f, 0.32f), Quaternion.identity, reticleMat);

            CreatePrimitiveNoCollider(PrimitiveType.Cylinder, "CenterDot", root.transform,
                new Vector3(0f, 0.01f, 0f), new Vector3(0.08f, 0.006f, 0.08f), Quaternion.identity, reticleMat);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ReticlePrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void CreateEventSystem()
        {
            GameObject eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            InputSystemUIInputModule uiModule = eventSystemGo.AddComponent<InputSystemUIInputModule>();
            uiModule.AssignDefaultActions();
        }

        private static void CreateOverlayUI(
            ARPlacementController placementController,
            BrowserARSurfaceProvider browserSurfaceProvider,
            WebXRHybridSurfaceProvider webxrSurfaceProvider,
            ARTurretShooterController shooterController,
            Sprite whiteSprite,
            Sprite triangleReticleSprite,
            Sprite cockpitSprite)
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

            // Combat HUD Panel (visible once ship/board is active)
            GameObject combatHud = CreateUIObject("CombatHudPanel", canvasGo.transform);
            StretchFull(combatHud.GetComponent<RectTransform>());

            // Non-blocking cockpit frame & subtle cracked canopy glass overlay
            GameObject cockpitGo = CreateUIObject("CockpitOverlay", combatHud.transform);
            StretchFull(cockpitGo.GetComponent<RectTransform>());
            Image cockpitImg = cockpitGo.AddComponent<Image>();
            cockpitImg.sprite = cockpitSprite;
            cockpitImg.raycastTarget = false;

            // Center Red Triangular Lock-On Reticle
            GameObject reticleGo = CreateUIObject("CenterLockReticle", combatHud.transform);
            RectTransform reticleRect = reticleGo.GetComponent<RectTransform>();
            reticleRect.anchorMin = new Vector2(0.5f, 0.5f);
            reticleRect.anchorMax = new Vector2(0.5f, 0.5f);
            reticleRect.sizeDelta = new Vector2(126f, 126f);
            Image reticleImg = reticleGo.AddComponent<Image>();
            reticleImg.sprite = triangleReticleSprite;
            reticleImg.color = new Color(0.95f, 0.25f, 0.22f, 0.85f);
            reticleImg.raycastTarget = false;

            // Top-center Wave, Score, and Green HP Bar
            Text waveLabel = CreateLabel("WaveLabel", combatHud.transform, uiFont, "WAVE 1", 28, TextAnchor.MiddleCenter, new Color(0.98f, 0.78f, 0.28f, 1f));
            RectTransform waveRect = waveLabel.rectTransform;
            waveRect.anchorMin = new Vector2(0.5f, 1f);
            waveRect.anchorMax = new Vector2(0.5f, 1f);
            waveRect.pivot = new Vector2(0.5f, 1f);
            waveRect.anchoredPosition = new Vector2(0f, -150f);
            waveRect.sizeDelta = new Vector2(300f, 44f);

            Text scoreLabel = CreateLabel("ScoreText", combatHud.transform, uiFont, "0", 60, TextAnchor.MiddleCenter, new Color(0.32f, 0.90f, 1f, 1f));
            RectTransform scoreRect = scoreLabel.rectTransform;
            scoreRect.anchorMin = new Vector2(0.5f, 1f);
            scoreRect.anchorMax = new Vector2(0.5f, 1f);
            scoreRect.pivot = new Vector2(0.5f, 1f);
            scoreRect.anchoredPosition = new Vector2(0f, -196f);
            scoreRect.sizeDelta = new Vector2(460f, 80f);

            GameObject hpBgGo = CreateUIObject("EnemyHealthBarBG", combatHud.transform);
            RectTransform hpBgRect = hpBgGo.GetComponent<RectTransform>();
            hpBgRect.anchorMin = new Vector2(0.5f, 1f);
            hpBgRect.anchorMax = new Vector2(0.5f, 1f);
            hpBgRect.pivot = new Vector2(0.5f, 1f);
            hpBgRect.anchoredPosition = new Vector2(0f, -280f);
            hpBgRect.sizeDelta = new Vector2(480f, 26f);
            Image hpBg = hpBgGo.AddComponent<Image>();
            hpBg.color = new Color(0.06f, 0.10f, 0.14f, 0.78f);
            hpBg.raycastTarget = false;

            GameObject hpFillGo = CreateUIObject("EnemyHealthFill", hpBgGo.transform);
            StretchFull(hpFillGo.GetComponent<RectTransform>(), 3f);
            Image hpFill = hpFillGo.AddComponent<Image>();
            hpFill.sprite = whiteSprite;
            hpFill.type = Image.Type.Filled;
            hpFill.fillMethod = Image.FillMethod.Horizontal;
            hpFill.fillOrigin = 0;
            hpFill.fillAmount = 1f;
            hpFill.color = new Color(0.18f, 0.88f, 0.62f, 1f);
            hpFill.raycastTarget = false;

            // Bottom-center 20-segment Cyan Energy Bar
            const int segmentCount = 20;
            GameObject energyBarGo = CreateUIObject("EnergyBar", combatHud.transform);
            RectTransform energyRect = energyBarGo.GetComponent<RectTransform>();
            energyRect.anchorMin = new Vector2(0.5f, 0f);
            energyRect.anchorMax = new Vector2(0.5f, 0f);
            energyRect.pivot = new Vector2(0.5f, 0f);
            energyRect.anchoredPosition = new Vector2(0f, 198f);
            energyRect.sizeDelta = new Vector2(560f, 34f);

            HorizontalLayoutGroup hlg = energyBarGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            Image[] energySegments = new Image[segmentCount];
            for (int i = 0; i < segmentCount; i++)
            {
                GameObject segGo = CreateUIObject($"Seg_{i + 1}", energyBarGo.transform);
                Image segImg = segGo.AddComponent<Image>();
                segImg.color = new Color(0.18f, 0.85f, 1f, 1f);
                segImg.raycastTarget = false;
                energySegments[i] = segImg;
            }

            combatHud.SetActive(false);

            // Wire HUD references into shooter controller
            AssignObjectRef(shooterController, "combatHudPanel", combatHud);
            AssignObjectRef(shooterController, "reticleImage", reticleImg);
            AssignObjectRef(shooterController, "enemyHealthFill", hpFill);
            AssignObjectRef(shooterController, "scoreText", scoreLabel);
            AssignObjectRef(shooterController, "waveText", waveLabel);
            SerializedObject shooterSO = new SerializedObject(shooterController);
            SerializedProperty segProp = shooterSO.FindProperty("energySegments");
            segProp.arraySize = energySegments.Length;
            for (int i = 0; i < energySegments.Length; i++)
            {
                segProp.GetArrayElementAtIndex(i).objectReferenceValue = energySegments[i];
            }
            shooterSO.ApplyModifiedPropertiesWithoutUndo();

            // Optional QR ?target=... badge at top
            GameObject badgeGo = CreateUIObject("TargetBadge", canvasGo.transform);
            RectTransform badgeRect = badgeGo.GetComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 1f);
            badgeRect.anchorMax = new Vector2(0.5f, 1f);
            badgeRect.pivot = new Vector2(0.5f, 1f);
            badgeRect.anchoredPosition = new Vector2(0f, -64f);
            badgeRect.sizeDelta = new Vector2(560f, 64f);
            Image badgeBg = badgeGo.AddComponent<Image>();
            badgeBg.color = new Color(0.06f, 0.09f, 0.16f, 0.82f);
            badgeBg.raycastTarget = false;

            Text badgeText = CreateLabel("Label", badgeGo.transform, uiFont, "QR Target: -", 26, TextAnchor.MiddleCenter, new Color(0.22f, 0.85f, 0.96f, 1f));
            StretchFull(badgeText.rectTransform);

            // 1. Start Panel (required user tap gesture on iOS Safari)
            GameObject startPanel = CreateUIObject("StartPanel", canvasGo.transform);
            StretchFull(startPanel.GetComponent<RectTransform>());
            Image startBackdrop = startPanel.AddComponent<Image>();
            startBackdrop.color = new Color(0.04f, 0.06f, 0.10f, 0.68f);

            GameObject startCard = CreateUIObject("StartCard", startPanel.transform);
            RectTransform cardRect = startCard.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(760f, 440f);
            Image cardBg = startCard.AddComponent<Image>();
            cardBg.color = new Color(0.09f, 0.13f, 0.21f, 0.96f);

            Text titleLabel = CreateLabel("Title", startCard.transform, uiFont, "AR Turret Shooter", 46, TextAnchor.MiddleCenter, Color.white);
            RectTransform titleRect = titleLabel.rectTransform;
            titleRect.anchorMin = new Vector2(0.08f, 0.62f);
            titleRect.anchorMax = new Vector2(0.92f, 0.88f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            Text subtitleLabel = CreateLabel("Subtitle", startCard.transform, uiFont, "Aim with your phone & hold screen to fire laser", 28, TextAnchor.MiddleCenter, new Color(0.75f, 0.82f, 0.90f, 1f));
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
            hintRect.sizeDelta = new Vector2(820f, 110f);
            Image hintBg = hintPill.AddComponent<Image>();
            hintBg.color = new Color(0.05f, 0.08f, 0.14f, 0.82f);
            hintBg.raycastTarget = false;

            Text hintText = CreateLabel("HintText", hintPill.transform, uiFont, "Aim at a flat surface (or QR code) and tap to lock ship", 28, TextAnchor.MiddleCenter, Color.white);
            StretchFull(hintText.rectTransform, 24f);
            scanningPanel.SetActive(false);

            // 3. Placed Panel
            GameObject placedPanel = CreateUIObject("PlacedPanel", canvasGo.transform);
            StretchFull(placedPanel.GetComponent<RectTransform>());

            Button repositionButton = CreateButton("RepositionButton", placedPanel.transform, uiFont, "Reposition", new Vector2(280f, 82f), new Color(0.15f, 0.22f, 0.34f, 0.90f));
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

        private static Sprite CreateOrUpdateWhiteSprite(string assetPath)
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return ImportAsSprite(assetPath);
        }

        private static Sprite CreateOrUpdateTriangleReticleSprite(string assetPath)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            Vector2 a = new Vector2(size * 0.5f, size * 0.86f);
            Vector2 b = new Vector2(size * 0.14f, size * 0.22f);
            Vector2 c = new Vector2(size * 0.86f, size * 0.22f);

            DrawThickLine(tex, a, b, 5.5f, Color.white);
            DrawThickLine(tex, b, c, 5.5f, Color.white);
            DrawThickLine(tex, c, a, 5.5f, Color.white);
            // Small center lock dot
            DrawCircle(tex, new Vector2(size * 0.5f, size * 0.45f), 5f, Color.white);

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return ImportAsSprite(assetPath);
        }

        private static Sprite CreateOrUpdateCockpitOverlaySprite(string assetPath)
        {
            const int w = 512;
            const int h = 512;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    tex.SetPixel(x, y, clear);
                }
            }

            Color strutDark = new Color(0.11f, 0.12f, 0.14f, 0.90f);
            Color hazardAmber = new Color(0.85f, 0.64f, 0.16f, 0.85f);
            Color crackColor = new Color(0.05f, 0.06f, 0.08f, 0.55f);

            // Top-left & top-right mechanical cockpit struts
            DrawThickLine(tex, new Vector2(0f, h * 0.82f), new Vector2(w * 0.19f, h * 0.66f), 14f, strutDark);
            DrawThickLine(tex, new Vector2(w * 0.19f, h * 0.66f), new Vector2(w * 0.14f, h), 11f, strutDark);
            DrawThickLine(tex, new Vector2(w * 0.15f, h * 0.72f), new Vector2(w * 0.17f, h * 0.80f), 6f, hazardAmber);

            DrawThickLine(tex, new Vector2(w, h * 0.82f), new Vector2(w * 0.81f, h * 0.66f), 14f, strutDark);
            DrawThickLine(tex, new Vector2(w * 0.81f, h * 0.66f), new Vector2(w * 0.86f, h), 11f, strutDark);
            DrawThickLine(tex, new Vector2(w * 0.85f, h * 0.72f), new Vector2(w * 0.83f, h * 0.80f), 6f, hazardAmber);

            // Fine cracked canopy glass lines (subtle so camera feed stays super clear)
            DrawThickLine(tex, new Vector2(w * 0.19f, h * 0.66f), new Vector2(w * 0.24f, h * 0.34f), 2.0f, crackColor);
            DrawThickLine(tex, new Vector2(w * 0.24f, h * 0.34f), new Vector2(w * 0.10f, h * 0.14f), 1.6f, crackColor);
            DrawThickLine(tex, new Vector2(w * 0.24f, h * 0.34f), new Vector2(w * 0.36f, h * 0.18f), 1.4f, crackColor);
            DrawThickLine(tex, new Vector2(w * 0.81f, h * 0.66f), new Vector2(w * 0.76f, h * 0.26f), 1.8f, crackColor);

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return ImportAsSprite(assetPath);
        }

        private static Sprite ImportAsSprite(string assetPath)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static void DrawThickLine(Texture2D tex, Vector2 a, Vector2 b, float thickness, Color color)
        {
            float half = thickness * 0.5f;
            int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, b.x) - half - 1), 0, tex.width - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, b.x) + half + 1), 0, tex.width - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, b.y) - half - 1), 0, tex.height - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, b.y) + half + 1), 0, tex.height - 1);

            Vector2 ab = b - a;
            float abLenSq = ab.sqrMagnitude;
            if (abLenSq < 0.0001f) return;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLenSq);
                    float dist = Vector2.Distance(p, a + ab * t);
                    if (dist <= half)
                    {
                        float alpha = Mathf.Clamp01((half - dist) + 0.5f);
                        Color existing = tex.GetPixel(x, y);
                        float outA = color.a * alpha;
                        if (outA > existing.a)
                        {
                            tex.SetPixel(x, y, new Color(color.r, color.g, color.b, outA));
                        }
                    }
                }
            }
        }

        private static void DrawCircle(Texture2D tex, Vector2 center, float radius, Color color)
        {
            int minX = Mathf.Clamp(Mathf.FloorToInt(center.x - radius - 1), 0, tex.width - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(center.x + radius + 1), 0, tex.width - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt(center.y - radius - 1), 0, tex.height - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt(center.y + radius + 1), 0, tex.height - 1);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (Vector2.Distance(new Vector2(x, y), center) <= radius)
                    {
                        tex.SetPixel(x, y, color);
                    }
                }
            }
        }

        private static GameObject CreatePrimitiveNoCollider(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Quaternion localRot,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                Object.DestroyImmediate(col);
            }
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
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
            Text label = CreateLabel("Label", go.transform, font, text, 30, TextAnchor.MiddleCenter, Color.white);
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
