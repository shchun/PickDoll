using UnityEngine;
using UnityEngine.UI;

namespace PickDoll
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class HudShortcutIcon : MaskableGraphic
    {
        internal enum Shape { Book, Gear, Trophy, Back }
        Shape shape;
        internal string AccessibleName { get; private set; }

        internal static void Add(RectTransform target, Shape shape, string korean, string english)
        {
            string label = Application.systemLanguage == SystemLanguage.English ? english : korean;
            var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(target, false);
            rect.sizeDelta = new Vector2(40, 40);
            var icon = rect.gameObject.AddComponent<HudShortcutIcon>();
            icon.shape = shape;
            icon.AccessibleName = label;
            icon.color = new Color(1, .94f, .91f);
            icon.raycastTarget = false;
            icon.SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (shape == Shape.Back)
            {
                var tip = new Vector2(-15, 0);
                Stroke(mesh, new Vector2(-3, 11), tip);
                Stroke(mesh, tip, new Vector2(-3, -11));
                Stroke(mesh, tip, new Vector2(15, 0));
                return;
            }

            if (shape == Shape.Trophy)
            {
                Quad(mesh, new Vector2(-10, 14), new Vector2(10, 14), new Vector2(8, 1), new Vector2(-8, 1));
                Quad(mesh, new Vector2(-8, 1), new Vector2(8, 1), new Vector2(3, -5), new Vector2(-3, -5));
                Stroke(mesh, new Vector2(-9, 10), new Vector2(-16, 10));
                Stroke(mesh, new Vector2(-16, 10), new Vector2(-14, 3));
                Stroke(mesh, new Vector2(-14, 3), new Vector2(-8, 1));
                Stroke(mesh, new Vector2(9, 10), new Vector2(16, 10));
                Stroke(mesh, new Vector2(16, 10), new Vector2(14, 3));
                Stroke(mesh, new Vector2(14, 3), new Vector2(8, 1));
                Stroke(mesh, new Vector2(0, -5), new Vector2(0, -13));
                Stroke(mesh, new Vector2(-9, -13), new Vector2(9, -13));
                return;
            }

            if (shape == Shape.Gear)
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
