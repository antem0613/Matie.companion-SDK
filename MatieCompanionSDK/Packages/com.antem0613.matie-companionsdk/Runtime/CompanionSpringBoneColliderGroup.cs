using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 揺れモノのコライダーのまとまり（DesktopAgent の spec/sdk.md §2.7）。<see cref="CompanionSpringBone"/> はグループ単位で当たる相手を選ぶ。
/// エクスポート時に、揺れモノが指しているものだけを companion_data に書き、このコンポーネントは取り除く
/// </summary>
[AddComponentMenu("Matie.companion/Spring Bone Collider Group")]
public class CompanionSpringBoneColliderGroup : MonoBehaviour, ICompanionAuthoring
{
    public string groupName = "";
    public List<CompanionSpringBoneCollider> colliders = new List<CompanionSpringBoneCollider>();

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        foreach (var collider in colliders)
        {
            if (collider != null) collider.DrawGizmo(new Color(1f, 0.6f, 0.2f, 0.9f));
        }
    }
#endif
}
