using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// 疑似デスクトップの見た目の部品。テーマのスタイルシートに頼らず、要素ごとに直接スタイルを付ける
    /// （作者のプロジェクトにランタイム用のテーマがあるとは限らないため）
    /// </summary>
    static class EmulatorStyles
    {
        static Font s_font;

        /// <summary>日本語を表示できる OS のフォント</summary>
        public static Font Font
        {
            get
            {
                if (s_font == null)
                {
                    s_font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS UI Gothic", "Arial" }, 14);
                }
                return s_font;
            }
        }

        /// <summary>上から下へのグラデーションの画像</summary>
        public static Texture2D VerticalGradient(Color top, Color bottom)
        {
            const int Height = 64;
            var texture = new Texture2D(1, Height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "EmulatorWallpaper" };
            for (int y = 0; y < Height; y++)
            {
                //テクスチャの y は下から
                texture.SetPixel(0, y, Color.Lerp(bottom, top, y / (Height - 1f)));
            }
            texture.Apply();
            return texture;
        }

        public static void Border(VisualElement element, Color color, float width)
        {
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
        }

        /// <summary>押せる文字（テーマがなくても見えるボタン）</summary>
        public static VisualElement Button(string text, System.Action onClick, Color background, Color textColor)
        {
            var button = new Label(text);
            button.style.backgroundColor = background;
            button.style.color = textColor;
            button.style.paddingLeft = 10;
            button.style.paddingRight = 10;
            button.style.paddingTop = 4;
            button.style.paddingBottom = 4;
            button.style.marginRight = 4;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.AddManipulator(new Clickable(onClick));
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = Color.Lerp(background, Color.white, 0.2f));
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = background);
            return button;
        }

        public static VisualElement TaskbarButton(string text, System.Action onClick)
        {
            return Button(text, onClick, new Color(0.24f, 0.24f, 0.28f), Color.white);
        }

        public static VisualElement TitleButton(string text, System.Action onClick)
        {
            var button = Button(text, onClick, new Color(0, 0, 0, 0), new Color(0.2f, 0.2f, 0.25f));
            button.style.marginRight = 0;
            button.style.height = 28;
            return button;
        }
    }
}
