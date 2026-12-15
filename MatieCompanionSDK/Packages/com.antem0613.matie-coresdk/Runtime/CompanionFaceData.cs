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

    /// <summary>1 つの感情の表情（その感情が強さ 1 のときのシェイプキー）</summary>
    [Serializable]
    public class CompanionFaceExpression
    {
        /// <summary><see cref="CompanionEmotions"/> の名前</summary>
        public string emotion = "";
        public List<CompanionBlendShapeWeight> shapes = new List<CompanionBlendShapeWeight>();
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
    /// 表情とリップシンク（schemaVersion 1.7 以降）。アプリは応答の感情（desktop_agent.emotion）で表情を、
    /// 話している声の母音と大きさで口の形を、シェイプキーで出す（<see cref="CompanionFaceRunner"/>）。空（古いデータも含む）なら何もしない
    /// </summary>
    [Serializable]
    public class CompanionFaceData
    {
        public List<CompanionFaceExpression> expressions = new List<CompanionFaceExpression>();
        public List<CompanionLipSyncShape> lipSync = new List<CompanionLipSyncShape>();

        public bool HasExpressions => HasAnyShape(expressions);
        public bool HasLipSync => HasAnyShape(lipSync);

        static bool HasAnyShape(List<CompanionFaceExpression> list)
        {
            if (list == null) return false;
            foreach (var item in list)
            {
                if (item?.shapes != null && item.shapes.Count > 0) return true;
            }
            return false;
        }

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
