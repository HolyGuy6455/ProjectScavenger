using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class EnemyIconCaptureTool
{
    private const string EnemyPrefabDirectory = "Assets/Resources/Prefabs/Enemy";
    private const string OutputAssetDirectory = "Assets/Resources/Enemies";
    private const int CaptureResolution = 1024;
    private const int OutputResolution = 512;
    private const float FieldOfViewDeg = 28f;
    private const float DefaultAzimuthDeg = 32f;
    private const float DefaultElevationDeg = 14f;
    private const float BoundsMarginFactor = 1.08f;
    private const float CropPaddingRatio = 0.08f;

    private static readonly string[] DefaultPrefabNames =
    {
        "Animal_Boar",
        "Animal_Rooster",
        "Boss_Brownie",
        "SecurityRobot",
        "Boss_SecurityRobot",
        "WorkerRobot_Normal",
        "WorkerRobot_Diligent",
        "WorkerRobot_Coward",
        "Proctor"
    };

    private readonly struct ViewOverride
    {
        public readonly float AzimuthDeg;
        public readonly float ElevationDeg;
        public readonly float DistanceMultiplier;
        public readonly float TargetHeightNormalized;
        public readonly string ClipName;
        public readonly float ClipNormalizedTime;

        public ViewOverride(
            float azimuthDeg,
            float elevationDeg,
            float distanceMultiplier = 1f,
            float targetHeightNormalized = 0.5f,
            string clipName = null,
            float clipNormalizedTime = 0f)
        {
            AzimuthDeg = azimuthDeg;
            ElevationDeg = elevationDeg;
            DistanceMultiplier = distanceMultiplier;
            TargetHeightNormalized = targetHeightNormalized;
            ClipName = clipName;
            ClipNormalizedTime = clipNormalizedTime;
        }
    }

    private static readonly Dictionary<string, ViewOverride> ViewOverrides = new Dictionary<string, ViewOverride>(StringComparer.Ordinal)
    {
        { "Boss_SecurityRobot", new ViewOverride(DefaultAzimuthDeg, DefaultElevationDeg, clipName: "Boss_Idle", clipNormalizedTime: 0f) }
    };

    [MenuItem("Tools/Scavenger/Capture Enemy Icons")]
    public static void CaptureAllEnemyIcons()
    {
        string summary = CaptureEnemyIcons();
        Debug.Log(summary);
    }

    public static string CaptureEnemyIcons(string[] prefabNames = null)
    {
        string[] targets = (prefabNames != null && prefabNames.Length > 0) ? prefabNames : DefaultPrefabNames;
        EnsureOutputDirectoryExists();

        var generatedAssetPaths = new List<string>(targets.Length);
        var report = new StringBuilder();
        report.AppendLine("[EnemyIconCaptureTool] Capture results:");

        foreach (string prefabName in targets)
        {
            if (string.IsNullOrWhiteSpace(prefabName)) continue;

            string trimmedName = prefabName.Trim();
            string prefabAssetPath = $"{EnemyPrefabDirectory}/{trimmedName}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath);
            if (prefab == null)
            {
                report.AppendLine($"- SKIP {trimmedName}: Prefab not found at {prefabAssetPath}");
                continue;
            }

            string outputAssetPath = $"{OutputAssetDirectory}/{trimmedName}.png";
            bool opaqueCornerDetected;
            string error;
            bool ok = CapturePrefabToPng(prefab, trimmedName, outputAssetPath, out opaqueCornerDetected, out error);
            if (!ok)
            {
                report.AppendLine($"- FAIL {trimmedName}: {error}");
                continue;
            }

            generatedAssetPaths.Add(outputAssetPath);
            if (opaqueCornerDetected)
            {
                Debug.LogWarning($"[EnemyIconCaptureTool] {trimmedName}: Corner pixel had non-zero alpha; verify transparent background.");
                report.AppendLine($"- WARN {trimmedName} -> {outputAssetPath} (opaque corner detected)");
            }
            else
            {
                report.AppendLine($"- OK {trimmedName} -> {outputAssetPath}");
            }
        }

        AssetDatabase.Refresh();

        foreach (string assetPath in generatedAssetPaths)
        {
            ConfigureSpriteImporter(assetPath);
        }

        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static void EnsureOutputDirectoryExists()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
        string fullDir = Path.Combine(projectRoot, OutputAssetDirectory);
        if (!Directory.Exists(fullDir))
        {
            Directory.CreateDirectory(fullDir);
        }
    }

    private static bool CapturePrefabToPng(
        GameObject prefab,
        string prefabName,
        string outputAssetPath,
        out bool opaqueCornerDetected,
        out string error)
    {
        opaqueCornerDetected = false;
        error = null;

        Scene previewScene = EditorSceneManager.NewPreviewScene();
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture rt = null;
        Texture2D rawTexture = null;
        Texture2D outputTexture = null;
        var temporaryMeshes = new List<Mesh>();

        try
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(prefab, previewScene) as GameObject;
            if (instance == null)
            {
                instance = UnityEngine.Object.Instantiate(prefab);
                SceneManager.MoveGameObjectToScene(instance, previewScene);
            }

            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            PrepareInstanceForCapture(instance, prefabName);

            if (!TryComputeVisualBounds(instance, temporaryMeshes, out Bounds bounds))
            {
                error = "No enabled MeshRenderer or SkinnedMeshRenderer bounds found.";
                return false;
            }

            CreateThreePointLighting(previewScene);

            GameObject camObj = new GameObject("CaptureCamera");
            SceneManager.MoveGameObjectToScene(camObj, previewScene);
            Camera cam = camObj.AddComponent<Camera>();
            cam.scene = previewScene;
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = FieldOfViewDeg;
            cam.aspect = 1f;
            cam.allowHDR = false;
            cam.allowMSAA = false;

            UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = false;
            camData.renderShadows = false;
            camData.antialiasing = AntialiasingMode.None;
            camData.stopNaN = false;

            FrameCameraOnBounds(cam, bounds, prefabName);

            rt = new RenderTexture(CaptureResolution, CaptureResolution, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            rawTexture = new Texture2D(CaptureResolution, CaptureResolution, TextureFormat.RGBA32, false);
            rawTexture.ReadPixels(new Rect(0, 0, CaptureResolution, CaptureResolution), 0, 0);
            rawTexture.Apply(false, false);

            Color32[] rawPixels = rawTexture.GetPixels32();
            opaqueCornerDetected = HasOpaqueCorner(rawPixels, CaptureResolution, CaptureResolution);

            outputTexture = CropAndDownsample(rawPixels, CaptureResolution, CaptureResolution, OutputResolution);
            byte[] pngBytes = outputTexture.EncodeToPNG();

            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? string.Empty;
            string fullOutputPath = Path.Combine(projectRoot, outputAssetPath);
            File.WriteAllBytes(fullOutputPath, pngBytes);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            RenderTexture.active = prevActive;
            if (rt != null)
            {
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            if (rawTexture != null) UnityEngine.Object.DestroyImmediate(rawTexture);
            if (outputTexture != null) UnityEngine.Object.DestroyImmediate(outputTexture);
            for (int i = 0; i < temporaryMeshes.Count; i++)
            {
                if (temporaryMeshes[i] != null) UnityEngine.Object.DestroyImmediate(temporaryMeshes[i]);
            }
            EditorSceneManager.ClosePreviewScene(previewScene);
        }
    }

    private static void PrepareInstanceForCapture(GameObject instance, string prefabName)
    {
        foreach (Canvas canvas in instance.GetComponentsInChildren<Canvas>(true))
        {
            canvas.gameObject.SetActive(false);
        }

        foreach (ParticleSystem ps in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        foreach (ParticleSystemRenderer psr in instance.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            psr.enabled = false;
        }

        foreach (TrailRenderer tr in instance.GetComponentsInChildren<TrailRenderer>(true))
        {
            tr.enabled = false;
        }

        foreach (LineRenderer lr in instance.GetComponentsInChildren<LineRenderer>(true))
        {
            lr.enabled = false;
        }

        if (ViewOverrides.TryGetValue(prefabName, out ViewOverride viewOverride) && !string.IsNullOrEmpty(viewOverride.ClipName))
        {
            TrySampleClip(instance, viewOverride.ClipName, viewOverride.ClipNormalizedTime);
        }

        foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
        {
            animator.enabled = false;
        }

        foreach (SkinnedMeshRenderer smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            smr.updateWhenOffscreen = true;
        }
    }

    private static void TrySampleClip(GameObject instance, string clipName, float normalizedTime)
    {
        foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
        {
            if (animator.runtimeAnimatorController == null) continue;
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip != null && string.Equals(clip.name, clipName, StringComparison.OrdinalIgnoreCase))
                {
                    clip.SampleAnimation(animator.gameObject, clip.length * Mathf.Clamp01(normalizedTime));
                    return;
                }
            }
        }
    }

    private static bool TryComputeVisualBounds(GameObject root, List<Mesh> temporaryMeshes, out Bounds combined)
    {
        combined = default;
        bool hasAny = false;

        foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (!smr.enabled || !smr.gameObject.activeInHierarchy) continue;

            if (smr.sharedMesh != null)
            {
                Mesh baked = new Mesh();
                temporaryMeshes.Add(baked);
                // BakeMesh(mesh, false) already applies smr.transform.lossyScale; applying localToWorldMatrix would double-scale.
                smr.BakeMesh(baked, false);
                Vector3[] vertices = baked.vertices;
                if (vertices != null && vertices.Length > 0)
                {
                    Matrix4x4 trsNoScale = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        EncapsulatePoint(ref combined, ref hasAny, trsNoScale.MultiplyPoint3x4(vertices[i]));
                    }
                    continue;
                }
            }

            EncapsulateBounds(ref combined, ref hasAny, smr.bounds);
        }

        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;

            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Vector3[] vertices = mf.sharedMesh.vertices;
                if (vertices != null && vertices.Length > 0)
                {
                    Matrix4x4 l2w = mr.transform.localToWorldMatrix;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        EncapsulatePoint(ref combined, ref hasAny, l2w.MultiplyPoint3x4(vertices[i]));
                    }
                    continue;
                }
            }

            EncapsulateBounds(ref combined, ref hasAny, mr.bounds);
        }

        return hasAny;
    }

    private static void EncapsulatePoint(ref Bounds bounds, ref bool hasAny, Vector3 point)
    {
        if (!hasAny)
        {
            bounds = new Bounds(point, Vector3.zero);
            hasAny = true;
        }
        else
        {
            bounds.Encapsulate(point);
        }
    }

    private static void EncapsulateBounds(ref Bounds bounds, ref bool hasAny, Bounds next)
    {
        if (!hasAny)
        {
            bounds = next;
            hasAny = true;
        }
        else
        {
            bounds.Encapsulate(next);
        }
    }

    private static void CreateThreePointLighting(Scene scene)
    {
        // Key light: warm white, front-left-top
        CreateDirectionalLight(scene, "KeyLight", new Vector3(28f, -155f, 0f), new Color(1f, 0.96f, 0.90f), 1.35f);
        // Fill light: cool soft, front-right
        CreateDirectionalLight(scene, "FillLight", new Vector3(14f, 130f, 0f), new Color(0.80f, 0.88f, 1f), 0.55f);
        // Rim light: back-top highlight for silhouette separation
        CreateDirectionalLight(scene, "RimLight", new Vector3(32f, 25f, 0f), new Color(0.92f, 0.96f, 1f), 0.70f);
    }

    private static void CreateDirectionalLight(Scene scene, string name, Vector3 eulerAngles, Color color, float intensity)
    {
        GameObject lightObj = new GameObject(name);
        SceneManager.MoveGameObjectToScene(lightObj, scene);
        lightObj.transform.rotation = Quaternion.Euler(eulerAngles);
        Light light = lightObj.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
    }

    private static void FrameCameraOnBounds(Camera cam, Bounds bounds, string prefabName)
    {
        ViewOverride view = ViewOverrides.TryGetValue(prefabName, out var custom)
            ? custom
            : new ViewOverride(DefaultAzimuthDeg, DefaultElevationDeg);

        Vector3 target = new Vector3(
            bounds.center.x,
            Mathf.Lerp(bounds.min.y, bounds.max.y, view.TargetHeightNormalized),
            bounds.center.z);

        Quaternion viewRot = Quaternion.Euler(view.ElevationDeg, view.AzimuthDeg, 0f);
        Vector3 dirFromTarget = viewRot * Vector3.forward;
        Vector3 camForward = -dirFromTarget;
        Vector3 camRight = Vector3.Cross(Vector3.up, camForward).normalized;
        Vector3 camUp = Vector3.Cross(camForward, camRight).normalized;

        float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float tanHalfFov = Mathf.Tan(halfFovRad);

        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        float requiredDist = 0.5f;

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    Vector3 corner = new Vector3(
                        ix == 0 ? min.x : max.x,
                        iy == 0 ? min.y : max.y,
                        iz == 0 ? min.z : max.z);

                    Vector3 rel = corner - target;
                    float projRight = Mathf.Abs(Vector3.Dot(rel, camRight));
                    float projUp = Mathf.Abs(Vector3.Dot(rel, camUp));
                    float projDepth = Vector3.Dot(rel, camForward);

                    float distForCorner = Mathf.Max(projRight, projUp) * BoundsMarginFactor / tanHalfFov - projDepth;
                    if (distForCorner > requiredDist) requiredDist = distForCorner;
                }
            }
        }

        requiredDist *= view.DistanceMultiplier;
        cam.transform.position = target + dirFromTarget * requiredDist;
        cam.transform.rotation = Quaternion.LookRotation(camForward, Vector3.up);
        cam.nearClipPlane = Mathf.Max(0.05f, requiredDist * 0.05f);
        cam.farClipPlane = requiredDist * 4f + bounds.size.magnitude;
    }

    private static bool HasOpaqueCorner(Color32[] pixels, int width, int height)
    {
        int[] cornerIndices =
        {
            0,
            width - 1,
            (height - 1) * width,
            height * width - 1
        };

        for (int i = 0; i < cornerIndices.Length; i++)
        {
            if (pixels[cornerIndices[i]].a > 0) return true;
        }
        return false;
    }

    private static Texture2D CropAndDownsample(Color32[] src, int srcW, int srcH, int dstSize)
    {
        int minX = srcW;
        int minY = srcH;
        int maxX = -1;
        int maxY = -1;

        for (int y = 0; y < srcH; y++)
        {
            int rowOffset = y * srcW;
            for (int x = 0; x < srcW; x++)
            {
                if (src[rowOffset + x].a > 5)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        float cropX0;
        float cropY0;
        float cropSide;

        if (maxX < minX || maxY < minY)
        {
            cropX0 = 0f;
            cropY0 = 0f;
            cropSide = srcW;
        }
        else
        {
            float contentW = maxX - minX + 1;
            float contentH = maxY - minY + 1;
            float side = Mathf.Max(contentW, contentH);
            cropSide = Mathf.Max(64f, side * (1f + CropPaddingRatio * 2f));
            float centerX = (minX + maxX + 1) * 0.5f;
            float centerY = (minY + maxY + 1) * 0.5f;
            cropX0 = centerX - cropSide * 0.5f;
            cropY0 = centerY - cropSide * 0.5f;
        }

        Color32[] dst = new Color32[dstSize * dstSize];
        float step = cropSide / dstSize;
        const int superSamples = 2;

        for (int dy = 0; dy < dstSize; dy++)
        {
            for (int dx = 0; dx < dstSize; dx++)
            {
                float sumR = 0f;
                float sumG = 0f;
                float sumB = 0f;
                float sumA = 0f;

                for (int sy = 0; sy < superSamples; sy++)
                {
                    float py = cropY0 + (dy + (sy + 0.5f) / superSamples) * step;
                    for (int sx = 0; sx < superSamples; sx++)
                    {
                        float px = cropX0 + (dx + (sx + 0.5f) / superSamples) * step;
                        SamplePremultipliedBilinear(src, srcW, srcH, px - 0.5f, py - 0.5f, ref sumR, ref sumG, ref sumB, ref sumA);
                    }
                }

                float invCount = 1f / (superSamples * superSamples);
                float avgA = sumA * invCount;
                if (avgA <= 0.002f)
                {
                    dst[dy * dstSize + dx] = new Color32(0, 0, 0, 0);
                }
                else
                {
                    float outR = Mathf.Clamp01(sumR / sumA);
                    float outG = Mathf.Clamp01(sumG / sumA);
                    float outB = Mathf.Clamp01(sumB / sumA);
                    float outA = Mathf.Clamp01(avgA);
                    dst[dy * dstSize + dx] = new Color32(
                        (byte)Mathf.RoundToInt(outR * 255f),
                        (byte)Mathf.RoundToInt(outG * 255f),
                        (byte)Mathf.RoundToInt(outB * 255f),
                        (byte)Mathf.RoundToInt(outA * 255f));
                }
            }
        }

        Texture2D result = new Texture2D(dstSize, dstSize, TextureFormat.RGBA32, false);
        result.SetPixels32(dst);
        result.Apply(false, false);
        return result;
    }

    private static void SamplePremultipliedBilinear(
        Color32[] src,
        int w,
        int h,
        float x,
        float y,
        ref float accR,
        ref float accG,
        ref float accB,
        ref float accA)
    {
        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(y);
        float fx = x - x0;
        float fy = y - y0;

        float w00 = (1f - fx) * (1f - fy);
        float w10 = fx * (1f - fy);
        float w01 = (1f - fx) * fy;
        float w11 = fx * fy;

        AccumulateTap(src, w, h, x0, y0, w00, ref accR, ref accG, ref accB, ref accA);
        AccumulateTap(src, w, h, x0 + 1, y0, w10, ref accR, ref accG, ref accB, ref accA);
        AccumulateTap(src, w, h, x0, y0 + 1, w01, ref accR, ref accG, ref accB, ref accA);
        AccumulateTap(src, w, h, x0 + 1, y0 + 1, w11, ref accR, ref accG, ref accB, ref accA);
    }

    private static void AccumulateTap(
        Color32[] src,
        int w,
        int h,
        int x,
        int y,
        float weight,
        ref float accR,
        ref float accG,
        ref float accB,
        ref float accA)
    {
        if (x < 0 || x >= w || y < 0 || y >= h) return;

        Color32 c = src[y * w + x];
        float a = c.a / 255f;
        if (a <= 0f) return;

        float wa = weight * a;
        accR += (c.r / 255f) * wa;
        accG += (c.g / 255f) * wa;
        accB += (c.b / 255f) * wa;
        accA += wa;
    }

    private static void ConfigureSpriteImporter(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.sRGBTexture = true;
        importer.maxTextureSize = OutputResolution;
        importer.SaveAndReimport();
    }
}
