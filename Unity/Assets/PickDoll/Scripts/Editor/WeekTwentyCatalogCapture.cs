using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PickDoll.Editor
{
    public static class WeekTwentyCatalogCapture
    {
        public static void Capture()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run the catalog capture in batch Edit Mode.");

            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                    !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
                    throw new InvalidOperationException("Catalog capture requires a graphics device and the project's URP asset.");

                EditorSceneManager.OpenScene(WeekTwentyBuilder.ScenePath);
                var book = UnityEngine.Object.FindAnyObjectByType<CollectionBook>();
                var ids = book.models.Select(body => body.GetComponent<PrizeIdentity>().SpeciesId).ToArray();
                if (ids.Length != 9 || ids.Distinct().Count() != 9 || ids[0] != "bear" ||
                    ids.Any(id => id.Length == 0 || id.Any(c => !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '_')))
                    throw new InvalidOperationException("Expected nine unique IDs with Mint Bear first.");

                string path = Path.Combine(Path.GetTempPath(), "PickDoll-Week20-Catalog-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(path);
                Debug.Log("PICKDOLL_WEEK20_CATALOG_OUTPUT " + path);
                var report = new StringBuilder();
                report.AppendLine("scene=" + WeekTwentyBuilder.ScenePath);
                report.AppendLine("mode=editor_edit_mode");
                report.AppendLine("unity=" + Application.unityVersion);
                report.AppendLine("graphics_api=" + SystemInfo.graphicsDeviceType);
                report.AppendLine("quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()]);
                report.AppendLine("pipeline=" + GraphicsSettings.currentRenderPipeline.name);
                int count = 0;
                bool valid = true;
                book.CaptureCatalogPreviewInEditMode((id, model, camera) =>
                {
                    var target = camera.targetTexture;
                    if (count == 0)
                        report.AppendLine($"target={target.width}x{target.height} depth_format={target.depthStencilFormat} near={camera.nearClipPlane} far={camera.farClipPlane}");
                    foreach (var angle in new[] { (name: "front", yaw: 0), (name: "oblique", yaw: -40), (name: "rear", yaw: 180) })
                    {
                        model.localRotation = Quaternion.Euler(0, angle.yaw, 0);
                        // Discard the first render, which can show incorrect material contrast.
                        if (count == 0)
                            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                        string name = $"{count / 3 + 1:00}-{id}-{angle.name}.png";
                        bool captured = SaveFrame(camera, target, Path.Combine(path, name));
                        report.AppendLine($"{name} yaw={angle.yaw} {(captured ? "PASS" : "FAIL_EMPTY")}");
                        valid &= captured;
                        count++;
                    }
                });
                File.WriteAllText(Path.Combine(path, "capture-report.txt"), report.ToString());
                if (!valid || count != 27)
                    throw new InvalidOperationException("Some catalog frames were empty or incomplete. See " + path);
                Debug.Log("PICKDOLL_WEEK20_CATALOG_PASS frames=27");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        static bool SaveFrame(Camera camera, RenderTexture target, string path)
        {
            var previous = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                var corner = pixels[0];
                int foreground = pixels.Count(p => Math.Abs(p.r - corner.r) + Math.Abs(p.g - corner.g) + Math.Abs(p.b - corner.b) > 24 &&
                    Math.Max(p.r, Math.Max(p.g, p.b)) > 24);
                if (foreground < 128) return false;
                File.WriteAllBytes(path, image.EncodeToPNG());
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
    }
}
