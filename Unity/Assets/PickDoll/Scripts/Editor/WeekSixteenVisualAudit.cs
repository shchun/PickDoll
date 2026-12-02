using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PickDoll.Editor
{
    public static class WeekSixteenVisualAudit
    {
        static string coldCase;
        static int warmFrames;
        static RenderPipelineAsset previousGlobal, previousQuality;
        static void Remember() { previousGlobal = GraphicsSettings.defaultRenderPipeline; previousQuality = QualitySettings.renderPipeline; }
        static void Restore() { GraphicsSettings.defaultRenderPipeline = previousGlobal; QualitySettings.renderPipeline = previousQuality; }
        public static void RunCold()
        {
            Remember();
            try
            {
                EditorSceneManager.OpenScene(WeekFifteenBuilder.ScenePath);
                coldCase = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--visual-case="))?.Substring(14) ?? "baseline";
                var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
                GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = pipeline;
                EditorApplication.delayCall += Cold;
            }
            catch (Exception e) { Abort(e); }
        }
        static void Abort(Exception e) { Restore(); Debug.LogException(e); EditorApplication.Exit(1); }
        static void Cold()
        {
            try { Capture(coldCase + "-cold"); warmFrames = 0; EditorApplication.update += Warm; }
            catch (Exception e) { Abort(e); }
        }
        static void Warm()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            if (++warmFrames < 30) return;
            EditorApplication.update -= Warm;
            try { Capture(coldCase + "-warm"); Restore(); Debug.Log("PICKDOLL_WEEK16_COLD_AUDIT_READY " + coldCase); EditorApplication.Exit(0); }
            catch (Exception e) { Abort(e); }
        }
        public static void Capture(string name, string directory = "Builds/Week16/VisualAudit")
        {
            var camera = Camera.main; var orbit = camera.GetComponent<OrbitView>();
            orbit.yaw = 0; orbit.elevation = 25; orbit.ZoomByRatio(2 / orbit.Zoom); orbit.Apply();
            camera.rect = new Rect(0, 0, 1, 1); camera.aspect = .75f; camera.ResetProjectionMatrix();
            var matrix = camera.projectionMatrix; matrix[1, 2] = 2 * orbit.zoomScreenOffset; camera.projectionMatrix = matrix;
            UnityEngine.Object.FindAnyObjectByType<CabinetViewFade>().Apply();
            var target = new RenderTexture(900, 1200, 24); target.Create();
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                var image = new Texture2D(900, 1200, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 900, 1200), 0, 0); image.Apply();
                Directory.CreateDirectory(directory); File.WriteAllBytes(directory + "/" + name + ".png", image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
            }
            finally { RenderTexture.active = previous; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
        }
    }
}
