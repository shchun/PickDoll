using UnityEngine;
using UnityEngine.UI;

namespace PickDoll
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class HudShortcutIcon : MaskableGraphic
    {
        bool gear;
        internal string AccessibleName { get; private set; }

        internal static void Add(RectTransform target, bool gear, string korean, string english)
        {
            string label = Application.systemLanguage == SystemLanguage.English ? english : korean;
            var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(target, false);
            rect.sizeDelta = new Vector2(40, 40);
            var icon = rect.gameObject.AddComponent<HudShortcutIcon>();
            icon.gear = gear;
            icon.AccessibleName = label;
            icon.color = new Color(1, .94f, .91f);
            icon.raycastTarget = false;
            icon.SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (gear)
            {
                const int segments = 32;
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2 / segments;
                    float b = (i + 1) * Mathf.PI * 2 / segments;
                    float ra = i % 4 is 1 or 2 ? 18 : 13.5f;
                    float rb = (i + 1) % 4 is 1 or 2 ? 18 : 13.5f;
                    var left = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var right = new Vector2(Mathf.Cos(b), Mathf.Sin(b));
                    Quad(mesh, left * 6, left * ra, right * rb, right * 6);
                }
                return;
            }

            var leftPage = new[] { new Vector2(0,-13), new Vector2(-16,-10), new Vector2(-16,13),
                new Vector2(-7,13), new Vector2(0,10) };
            var rightPage = new[] { new Vector2(0,10), new Vector2(7,13), new Vector2(16,13),
                new Vector2(16,-10), new Vector2(0,-13) };
            for (int i = 1; i < leftPage.Length; i++)
            {
                Stroke(mesh, leftPage[i - 1], leftPage[i]);
                Stroke(mesh, rightPage[i - 1], rightPage[i]);
            }
            Stroke(mesh, Vector2.up * 10, Vector2.down * 13);
        }

        void Stroke(VertexHelper mesh, Vector2 start, Vector2 end)
        {
            var offset = Vector2.Perpendicular((end - start).normalized) * 1.7f;
            Quad(mesh, start - offset, start + offset, end + offset, end - offset);
        }

        void Quad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            int i = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero);
            mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, color, Vector2.zero);
            mesh.AddVert(d, color, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
