using Il2Cpp;
using UnityEngine;

namespace SeamlessOutdoors
{
    // Builds the interface pieces of the mod from the game's own atlas and font.
    internal static class HudParts
    {
        // The game's HUD white.
        private static readonly Color WHITE = new Color(0.98f, 0.98f, 0.98f, 1f);

        internal static GameObject Node(string name, Transform parent, float x, float y)
        {
            var node = new GameObject(name);
            node.layer = parent.gameObject.layer;
            node.transform.SetParent(parent, false);
            node.transform.localPosition = new Vector3(x, y, 0f);
            return node;
        }

        internal static UISprite Sprite(Transform parent, UIAtlas atlas, string spriteName, int size, Color color, int depth)
        {
            UISprite sprite = Node(spriteName, parent, 0f, 0f).AddComponent<UISprite>();
            sprite.atlas = atlas;
            sprite.spriteName = spriteName;
            sprite.width = size;
            sprite.height = size;
            sprite.color = color;
            sprite.depth = depth;
            return sprite;
        }

        internal static UILabel Label(Transform parent, Object font, int fontSize, UIWidget.Pivot pivot, float x, float y, float opacity, int depth)
        {
            UILabel label = Node("Label", parent, x, y).AddComponent<UILabel>();
            label.ambigiousFont = font;
            label.fontSize = fontSize;
            label.overflowMethod = UILabel.Overflow.ResizeFreely;
            label.pivot = pivot;
            label.effectStyle = UILabel.Effect.Shadow;
            label.color = new Color(WHITE.r, WHITE.g, WHITE.b, opacity);
            label.depth = depth;
            return label;
        }
    }
}
