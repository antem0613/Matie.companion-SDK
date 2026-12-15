using System;
using System.Collections.Generic;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// シェイプキー（ブレンドシェイプ）1 つと、そのかけ方。renderer はキャラクターのルートからのパス（<see cref="CompanionObjectPath"/>）の
    /// SkinnedMeshRenderer、weight はシェイプキーの値（0〜100）
    /// </summary>
    [Serializable]
    public class CompanionBlendShapeWeight
    {
        public string rendererPath = "";
        public string blendShape = "";
        public float weight = 100f;
    }

    /// <summary>1 つの母音の口の形（その母音で声が最大のときのシェイプキー）</summary>
    [Serializable]
    public class CompanionLipSyncShape
    {
        /// <summary><see cref="CompanionLipSyncPhonemes"/> の名前（A・I・U・E・O）</summary>
        public string phoneme = "";
        public List<CompanionBlendShapeWeight> shapes = new List<CompanionBlendShapeWeight>();
    }

    /// <summary>口の形を分ける母音（アプリの音声の解析（uLipSync）が出す音素の名前）</summary>
    public static class CompanionLipSyncPhonemes
    {
        public const string A = "A";
        public const string I = "I";
        public const string U = "U";
        public const string E = "E";
        public const string O = "O";

        public static readonly string[] All = { A, I, U, E, O };
    }

    /// <summary>
    /// 表情とリップシンク（schemaVersion 1.7 以降。1.8 で表情をアニメーションクリップにした）（<see cref="CompanionFaceRunner"/>）。空（古いデータも含む）なら何もしない。
    /// <list type="bullet">
    /// <item>表情: 感情ごとのアニメーションクリップを、コントローラーの表情のレイヤー（<see cref="CompanionAnimatorParameters.EmotionLayer"/>）に入れて
    /// ループ再生する。応答の感情（desktop_agent.emotion）の強さで混ぜる。<see cref="emotions"/> はクリップのある感情の記録</item>
    /// <item>口: 話している声の母音と大きさで、母音ごとの口の形（シェイプキー）を混ぜる</item>
    /// </list>
    /// </summary>
    [Serializable]
    public class CompanionFaceData
    {
        /// <summary>表情のクリップがある感情（<see cref="CompanionEmotions"/> の名前。1.8 以降）。クリップそのものはコントローラーに入る</summary>
        public List<string> emotions = new List<string>();
        public List<CompanionLipSyncShape> lipSync = new List<CompanionLipSyncShape>();

        public bool HasExpressions => emotions != null && emotions.Count > 0;
        public bool HasLipSync => HasAnyShape(lipSync);

        static bool HasAnyShape(List<CompanionLipSyncShape> list)
        {
            if (list == null) return false;
            foreach (var item in list)
            {
                if (item?.shapes != null && item.shapes.Count > 0) return true;
            }
            return false;
        }
    }
}
