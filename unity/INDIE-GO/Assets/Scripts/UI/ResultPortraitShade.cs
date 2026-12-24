using UnityEngine;
using UnityEngine.UI;

namespace YutArena.UI
{
    // Keep the face clear while shading the title and the winner's name inside the portrait mask.
    public sealed class ResultPortraitShade : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect rect = GetPixelAdjustedRect();
            Band(0f, 1f);
            Band(.22f, .986f);
            Band(.34f, .95f);
            Band(.41f, .81f);
            Band(.53f, .24f);
            Band(.65f, 0f);
            Band(.84f, .07f);
            Band(1f, .83f);

            void Band(float height, float opacity)
            {
                int i = mesh.currentVertCount;
                float y = Mathf.Lerp(rect.yMin, rect.yMax, height);
                Color tint = color;
                tint.a *= opacity;
                mesh.AddVert(new Vector3(rect.xMin, y), tint, Vector2.zero);
                mesh.AddVert(new Vector3(rect.xMax, y), tint, Vector2.zero);
                if (i == 0) return;
                mesh.AddTriangle(i - 2, i, i + 1);
                mesh.AddTriangle(i - 2, i + 1, i - 1);
            }
        }
    }
}
