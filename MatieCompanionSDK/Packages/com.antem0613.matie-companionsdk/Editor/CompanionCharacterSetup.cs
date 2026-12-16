using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// キャラクターのルートに、SDK の設定のコンポーネントのうち足りないものを付ける（キャラクター設定のウィンドウで Target Model を選んだとき）。
/// 付けるのは、キャラクターの設定（CompanionDescripter。Animator も一緒に付く）・アニメーションの設定（CompanionAnimationSettings）・
/// 吹き出しの基準点（左右の SpeechBubbleAnchor）・表情とリップシンク（CompanionFace。口の形は名前から割り当てる）。
/// 付いているものは変えない。揺れモノとエフェクトは、どこに付けるかを作者が決めるので付けない
/// </summary>
public static class CompanionCharacterSetup
{
    /// <summary>付けたコンポーネントの名前（何も付けなければ空）</summary>
    public static List<string> SetupMissing(GameObject root)
    {
        var added = new List<string>();
        if (root == null) return added;

        if (root.GetComponent<CompanionDescripter>() == null)
        {
            bool hadAnimator = root.GetComponent<Animator>() != null;
            Undo.AddComponent<CompanionDescripter>(root);
            if (!hadAnimator) added.Add(nameof(Animator));
            added.Add(nameof(CompanionDescripter));
        }

        if (root.GetComponent<CompanionAnimationSettings>() == null)
        {
            Undo.AddComponent<CompanionAnimationSettings>(root);
            added.Add(nameof(CompanionAnimationSettings));
        }

        if (SpeechBubbleAnchorTools.FindAll(root).Length == 0)
        {
            SpeechBubbleAnchorTools.Setup(root);
            added.Add(nameof(SpeechBubbleAnchor));
        }

        if (CompanionFaceTools.Find(root) == null)
        {
            CompanionFaceTools.Setup(root);
            added.Add(nameof(CompanionFace));
        }

        return added;
    }
}
