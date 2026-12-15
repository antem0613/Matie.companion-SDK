using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（DesktopAgent の spec/sdk.md §2.7）。キャラクターのヒエラルキーに置いた空のオブジェクトに付ける。
/// エクスポート時に、正面を向いた状態でのルートからのオフセットを companion_data に書き、このコンポーネントは取り除く。
/// アプリでは、キャラクターの回転にもアニメーションにも追従しない（書き出したときの位置のまま）。
/// アプリは、この点を中心にした 100 ピクセル四方を基準にして、キャラクターの左右のどちらかに吹き出しを出す
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Matie.companion/Speech Bubble Anchor")]
public class SpeechBubbleAnchor : MonoBehaviour, ICompanionDataWriter
{
    /// <summary>アプリの吹き出しの基準の大きさ（ピクセル。CharacterSpeechBubbleUI）</summary>
    public const float ReferencePixels = 100f;

    /// <summary>
    /// 拡大率 1 のときの、アプリの 1 ピクセルのワールドの長さ。カメラは正投影で大きさ 4（高さ 8）、
    /// 描画の高さは 1920×1080 のモニターで 1080（docs/sdk-emulator.md）
    /// </summary>
    public const float WorldUnitsPerPixel = 8f / 1080f;

    public void WriteTo(CompanionDataWriteContext context)
    {
        var anchor = context.Data.speechBubbleAnchor;
        if (anchor.enabled)
        {
            context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnMultipleSpeechBubbleAnchors, name, isError: false));
            return;
        }

        anchor.enabled = true;
        anchor.offset = ComputeOffset(context.Root, transform);
    }

    /// <summary>ルートのローカル座標でのオフセット（ルートの回転・スケールを除く。正面は +Z）</summary>
    public static Vector3 ComputeOffset(Transform root, Transform anchor)
    {
        return root.InverseTransformPoint(anchor.position);
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        var root = FindRoot();
        float scale = root != null ? Mathf.Abs(root.lossyScale.x) : 1f;
        var rotation = root != null ? root.rotation : transform.rotation;
        float size = ReferencePixels * WorldUnitsPerPixel * scale;

        Gizmos.color = new Color(0.3f, 0.75f, 1f, 0.9f);
        Gizmos.DrawSphere(transform.position, size * 0.06f);
        //正面から見た 100 ピクセル四方（アプリの吹き出しの基準）
        Gizmos.matrix = Matrix4x4.TRS(transform.position, rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(size, size, 0f));
        Gizmos.matrix = Matrix4x4.identity;
    }

    Transform FindRoot()
    {
        var descriptor = GetComponentInParent<CompanionDescripter>();
        return descriptor != null ? descriptor.transform : transform.root;
    }
#endif
}
