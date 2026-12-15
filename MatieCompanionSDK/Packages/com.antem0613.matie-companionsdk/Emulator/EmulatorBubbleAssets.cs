using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// 吹き出しの画像とフォント（Emulator/Bubble）。画像はアプリの Sprites の speechBubble・thoughtBubble・thoughtBubble_2 と同じもの。
    /// フォントはアプリの M+ 1c の元のファイルがないため、和文が同じ M+ 1m（欧文だけ等幅）で代える
    /// </summary>
    static class EmulatorBubbleAssets
    {
        const string FolderName = "Emulator/Bubble/";
        const string FontFile = "mplus-1m-regular.ttf";

        static string s_folder;
        static Font s_font;

        static string Folder
        {
            get
            {
                if (s_folder == null)
                {
                    var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(EmulatorBubbleAssets).Assembly);
                    s_folder = (package != null ? package.assetPath : "Packages/com.antem0613.matie-companionsdk") + "/" + FolderName;
                }
                return s_folder;
            }
        }

        public static Font Font
        {
            get
            {
                if (s_font == null) s_font = AssetDatabase.LoadAssetAtPath<Font>(Folder + FontFile);
                return s_font;
            }
        }

        /// <summary>画像の中のスプライト（切り分けの枠を持つ）。読めなければ null</summary>
        public static Sprite LoadSprite(string fileName)
        {
            return AssetDatabase.LoadAllAssetsAtPath(Folder + fileName).OfType<Sprite>().FirstOrDefault();
        }
    }
}
