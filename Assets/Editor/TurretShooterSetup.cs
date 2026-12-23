using System.IO;
using ARGame.WebAR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ARGame.Editor
{
    /// <summary>
    /// One-click (and automatic first-run) setup for turret_1_3 firing mechanics,
    /// muzzle flashes, pooled bullets, impact sparks, crosshair, and Fire button.
    /// </summary>
    [InitializeOnLoad]
    public static class TurretShooterSetup
    {
        private const string MaterialsFolder = "Assets/Materials";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string BulletPrefabPath = PrefabsFolder + "/TurretBullet.prefab";
        private const string ImpactPrefabPath = PrefabsFolder + "/TurretImpactVFX.prefab";

        static TurretShooterSetup()
        {
            if (Application.isBatchMode)
            {
                return;
            }

            EditorApplication.delayCall += () =>
            {
                Scene active = SceneManager.GetActiveScene();
                if (!active.isLoaded || active.name != "ARGameScene")
                {
                    return;
                }

                GameObject turret = GameObject.Find("turret_");
                if (turret != null && turret.GetComponent<TurretShooterController>() == null)
                {
                    SetupTurretShooterMenu();
                }
            };
        }

        [MenuItem("AR Game/Add Turret Shooter & Effects")]
        public static void SetupTurretShooterMenu()
        {
            GameObject turret = GameObject.Find("turret_");
            if (turret == null)
            {
                Debug.LogError("[TurretShooterSetup] Could not find 'turret_' in the active scene.");
                return;
            }

            EnsureFolder(MaterialsFolder);
            EnsureFolder(PrefabsFolder);

            Material bulletMat = CreateUnlitMaterial(MaterialsFolder + "/AR_BulletMat.mat", new Color(0.25f, 0.95f, 1.0f, 1f));
            Material flashMat = CreateUnlitMaterial(MaterialsFolder + "/AR_MuzzleFlashMat.mat", new Color(1.0f, 0.72f, 0.18f, 1f));
            Material sparkMat = CreateUnlitMaterial(MaterialsFolder + "/AR_ImpactSparkMat.mat", new Color(1.0f, 0.58f, 0.12f, 1f));

            TurretBullet bulletPrefab = CreateOrUpdateBulletPrefab(bulletMat);
            ParticleSystem impactPrefab = CreateOrUpdateImpactPrefab(sparkMat);

            // Disable shadows on turret mesh renderers for mobile WebGL FPS
            foreach (MeshRenderer mr in turret.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            Transform head = FindChildByName(turret.transform, "turret_head1");
            Transform barrelL = FindChildByName(turret.transform, "turret_head1_barrel_l");
            Transform barrelR = FindChildByName(turret.transform, "turret_head1_barrel_r");

            Camera mainCam = Camera.main;
            Vector3 forwardDir = mainCam != null ? mainCam.transform.forward : turret.transform.forward;

            Transform muzzleL = CreateOrUpdateMuzzle(barrelL, "MuzzleL", forwardDir, flashMat, out GameObject flashL);
            Transform muzzleR = CreateOrUpdateMuzzle(barrelR, "MuzzleR", forwardDir, flashMat, out GameObject flashR);

            TurretShooterController shooter = turret.GetComponent<TurretShooterController>();
            if (shooter == null)
            {
                shooter = turret.AddComponent<TurretShooterController>();
            }

            AssignRef(shooter, "targetCamera", mainCam);
            AssignRef(shooter, "turretHead", head);
            AssignRef(shooter, "barrelLeft", barrelL);
            AssignRef(shooter, "barrelRight", barrelR);
            AssignRef(shooter, "muzzleLeft", muzzleL);
            AssignRef(shooter, "muzzleRight", muzzleR);
            AssignRef(shooter, "muzzleFlashLeft", flashL);
            AssignRef(shooter, "muzzleFlashRight", flashR);
            AssignRef(shooter, "bulletPrefab", bulletPrefab);
            AssignRef(shooter, "impactVfxPrefab", impactPrefab);

            SetupFireButtonAndCrosshair(shooter);

            EditorSceneManager.MarkSceneDirty(turret.scene);
            EditorSceneManager.SaveScene(turret.scene);
            AssetDatabase.SaveAssets();

            Debug.Log("[TurretShooterSetup] Added Fire button, crosshair, alternating barrel shooting, recoil, muzzle flashes, pooled bullets, and impact sparks!");
        }

        [MenuItem("AR Game/Optimize Turret Textures for WebGL (512px)")]
        public static void OptimizeTurretTextures()
        {
            string texDir = "Assets/TD_Sci-Fi_Turret1_Example/Textures/Turret1";
            if (!Directory.Exists(texDir))
            {
                Debug.LogWarning("[TurretShooterSetup] Turret texture folder not found.");
                return;
            }

            string[] files = Directory.GetFiles(texDir, "*.png");
            int updated = 0;
            foreach (string file in files)
            {
                string assetPath = file.Replace('\\', '/');
                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                TextureImporterPlatformSettings webglSettings = importer.GetPlatformTextureSettings("WebGL");
                webglSettings.overridden = true;
                webglSettings.maxTextureSize = 512;
                webglSettings.textureCompression = TextureImporterCompression.Compressed;
                importer.SetPlatformTextureSettings(webglSettings);
                importer.SaveAndReimport();
                updated++;
            }

            Debug.Log($"[TurretShooterSetup] Set WebGL maxTextureSize = 512 on {updated} turret textures.");
        }

        private static Transform CreateOrUpdateMuzzle(
            Transform barrel,
            string muzzleName,
            Vector3 worldForward,
            Material flashMat,
            out GameObject flashObj)
        {
            flashObj = null;
            if (barrel == null)
            {
                return null;
            }

            Transform existing = barrel.Find(muzzleName);
            GameObject muzzleGo = existing != null ? existing.gameObject : new GameObject(muzzleName);
            if (existing == null)
            {
                muzzleGo.transform.SetParent(barrel, false);
            }

            // Place muzzle right at the front tip of the barrel mesh bounds
            Renderer r = barrel.GetComponent<Renderer>();
            if (r != null)
            {
                Vector3 center = r.bounds.center;
                Vector3 ext = r.bounds.extents;
                float projExtent = Mathf.Abs(worldForward.x) * ext.x + Mathf.Abs(worldForward.y) * ext.y + Mathf.Abs(worldForward.z) * ext.z;
                muzzleGo.transform.position = center + worldForward.normalized * projExtent;
                muzzleGo.transform.rotation = Quaternion.LookRotation(worldForward.normalized, Vector3.up);
            }
            else
            {
                muzzleGo.transform.localPosition = new Vector3(0f, 0f, 1.5f);
                muzzleGo.transform.localRotation = Quaternion.identity;
            }

            Transform existingFlash = muzzleGo.transform.Find("MuzzleFlash");
            if (existingFlash != null)
            {
                flashObj = existingFlash.gameObject;
            }
            else
            {
                flashObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                flashObj.name = "MuzzleFlash";
                flashObj.transform.SetParent(muzzleGo.transform, false);
                flashObj.transform.localPosition = Vector3.zero;
                flashObj.transform.localScale = new Vector3(0.45f, 0.45f, 0.9f);
                Object.DestroyImmediate(flashObj.GetComponent<Collider>());
                MeshRenderer mr = flashObj.GetComponent<MeshRenderer>();
                mr.sharedMaterial = flashMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            flashObj.SetActive(false);
            return muzzleGo.transform;
        }

        private static TurretBullet CreateOrUpdateBulletPrefab(Material bulletMat)
        {
            GameObject root = new GameObject("TurretBullet");

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            mesh.name = "BoltMesh";
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            mesh.transform.localScale = new Vector3(0.08f, 0.22f, 0.08f);
            Object.DestroyImmediate(mesh.GetComponent<Collider>());
            MeshRenderer mr = mesh.GetComponent<MeshRenderer>();
            mr.sharedMaterial = bulletMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.14f;
            trail.startWidth = 0.08f;
            trail.endWidth = 0.0f;
            trail.material = bulletMat;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.startColor = new Color(0.35f, 0.96f, 1f, 0.95f);
            trail.endColor = new Color(0.1f, 0.6f, 1f, 0f);

            TurretBullet bullet = root.AddComponent<TurretBullet>();
            AssignRef(bullet, "trailRenderer", trail);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BulletPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<TurretBullet>();
        }

        private static ParticleSystem CreateOrUpdateImpactPrefab(Material sparkMat)
        {
            GameObject root = new GameObject("TurretImpactVFX");
            ParticleSystem ps = root.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.35f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.gravityModifier = 0.6f;
            main.startColor = new Color(1.0f, 0.72f, 0.2f, 1f);
            main.maxParticles = 24;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 48f;
            shape.radius = 0.05f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystemRenderer psr = root.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = sparkMat;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, ImpactPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<ParticleSystem>();
        }

        private static void SetupFireButtonAndCrosshair(TurretShooterController shooter)
        {
            GameObject canvasGo = GameObject.Find("AROverlayCanvas");
            if (canvasGo == null)
            {
                Debug.LogWarning("[TurretShooterSetup] AROverlayCanvas not found; skipping Fire button creation.");
                return;
            }

            Transform placedPanel = canvasGo.transform.Find("PlacedPanel");
            Transform uiParent = placedPanel != null ? placedPanel : canvasGo.transform;
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Shift RepositionButton to bottom-left so Fire button gets bottom-right cleanly
            Transform repoTf = uiParent.Find("RepositionButton");
            if (repoTf != null)
            {
                RectTransform rr = repoTf.GetComponent<RectTransform>();
                rr.anchorMin = new Vector2(0f, 0f);
                rr.anchorMax = new Vector2(0f, 0f);
                rr.pivot = new Vector2(0f, 0f);
                rr.anchoredPosition = new Vector2(48f, 76f);
                rr.sizeDelta = new Vector2(280f, 92f);
            }

            // Create/Update Fire Button
            Transform existingFire = uiParent.Find("FireButton");
            GameObject fireGo = existingFire != null ? existingFire.gameObject : new GameObject("FireButton", typeof(RectTransform));
            if (existingFire == null)
            {
                fireGo.transform.SetParent(uiParent, false);
                Image img = fireGo.AddComponent<Image>();
                img.color = new Color(0.95f, 0.30f, 0.16f, 0.94f);

                GameObject labelGo = new GameObject("Label", typeof(RectTransform));
                labelGo.transform.SetParent(fireGo.transform, false);
                RectTransform lr = labelGo.GetComponent<RectTransform>();
                lr.anchorMin = Vector2.zero;
                lr.anchorMax = Vector2.one;
                lr.offsetMin = Vector2.zero;
                lr.offsetMax = Vector2.zero;

                Text label = labelGo.AddComponent<Text>();
                label.font = uiFont;
                label.text = "FIRE";
                label.fontSize = 44;
                label.fontStyle = FontStyle.Bold;
                label.alignment = TextAnchor.MiddleCenter;
                label.color = Color.white;
                label.raycastTarget = false;
            }

            RectTransform fireRect = fireGo.GetComponent<RectTransform>();
            fireRect.anchorMin = new Vector2(1f, 0f);
            fireRect.anchorMax = new Vector2(1f, 0f);
            fireRect.pivot = new Vector2(1f, 0f);
            fireRect.anchoredPosition = new Vector2(-48f, 76f);
            fireRect.sizeDelta = new Vector2(240f, 240f);

            HoldFireButton holdFire = fireGo.GetComponent<HoldFireButton>();
            if (holdFire == null)
            {
                holdFire = fireGo.AddComponent<HoldFireButton>();
            }
            AssignRef(holdFire, "shooter", shooter);

            // Create/Update Center Crosshair
            Transform existingCross = uiParent.Find("Crosshair");
            if (existingCross == null)
            {
                GameObject crossGo = new GameObject("Crosshair", typeof(RectTransform));
                crossGo.transform.SetParent(uiParent, false);
                RectTransform cr = crossGo.GetComponent<RectTransform>();
                cr.anchorMin = new Vector2(0.5f, 0.5f);
                cr.anchorMax = new Vector2(0.5f, 0.5f);
                cr.anchoredPosition = Vector2.zero;
                cr.sizeDelta = new Vector2(64f, 64f);

                CreateCrosshairPart(crossGo.transform, "Dot", Vector2.zero, new Vector2(10f, 10f));
                CreateCrosshairPart(crossGo.transform, "Top", new Vector2(0f, 22f), new Vector2(4f, 16f));
                CreateCrosshairPart(crossGo.transform, "Bottom", new Vector2(0f, -22f), new Vector2(4f, 16f));
                CreateCrosshairPart(crossGo.transform, "Left", new Vector2(-22f, 0f), new Vector2(16f, 4f));
                CreateCrosshairPart(crossGo.transform, "Right", new Vector2(22f, 0f), new Vector2(16f, 4f));
            }
        }

        private static void CreateCrosshairPart(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            GameObject part = new GameObject(name, typeof(RectTransform));
            part.transform.SetParent(parent, false);
            RectTransform rt = part.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = part.AddComponent<Image>();
            img.color = new Color(0.25f, 0.95f, 1f, 0.85f);
            img.raycastTarget = false;
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == targetName)
                {
                    return t;
                }
            }
            return null;
        }

        private static Material CreateUnlitMaterial(string path, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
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

        private static void AssignRef(Object target, string propName, Object value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string folder = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(folder))
            {
                EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, folder);
            }
        }
    }
}
