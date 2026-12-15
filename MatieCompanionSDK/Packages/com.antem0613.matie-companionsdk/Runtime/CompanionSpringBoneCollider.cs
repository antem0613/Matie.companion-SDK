using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 揺れモノが当たるコライダー（DesktopAgent の spec/sdk.md §2.7）。頭・体・腕などの骨に付け、<see cref="CompanionSpringBoneColliderGroup"/> にまとめる。
/// エクスポート時に companion_data に書き、このコンポーネントは取り除く
/// </summary>
[AddComponentMenu("Matie.companion/Spring Bone Collider")]
public class CompanionSpringBoneCollider : MonoBehaviour, ICompanionAuthoring
{
    public CompanionSpringBoneColliderShape shape = CompanionSpringBoneColliderShape.Sphere;

    [Tooltip("中心（カプセルなら一方の端）。このオブジェクトのローカル座標")]
    public Vector3 offset;

    [Tooltip("半径（キャラクターの拡大率 1 のときのワールドの長さ）")]
    public float radius = 0.05f;

    [Tooltip("カプセルのもう一方の端。このオブジェクトのローカル座標")]
    public Vector3 tail = new Vector3(0f, 0.1f, 0f);

    /// <summary>companion_data に書く形にする。path はルートからのパス</summary>
    public CompanionSpringBoneColliderData ToData(string path)
    {
        return new CompanionSpringBoneColliderData
        {
            path = path,
            shape = shape,
            offset = offset,
            radius = radius,
            tail = tail,
        };
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        DrawGizmo(new Color(1f, 0.6f, 0.2f, 0.9f));
    }

    public void DrawGizmo(Color color)
    {
        Gizmos.color = color;
        float scale = CompanionSpringBone.FindRootScale(transform);
        var head = transform.TransformPoint(offset);
        Gizmos.DrawWireSphere(head, radius * scale);
        if (shape == CompanionSpringBoneColliderShape.Capsule)
        {
            var end = transform.TransformPoint(tail);
            Gizmos.DrawWireSphere(end, radius * scale);
            Gizmos.DrawLine(head, end);
        }
    }
#endif
}
