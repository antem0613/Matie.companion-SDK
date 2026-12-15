using System.Collections.Generic;
using System.Text;
using Antem0613.MatieCoreSDK;
using UniVRM10;
using UnityEditor;
using UnityEngine;

/// <summary>
/// VRM 1.0 の揺れモノ（Vrm10Instance の SpringBone）を、SDK の揺れモノ（CompanionSpringBone など）に変換する（DesktopAgent の spec/sdk.md §2.7）。
/// 変換したあと VRM の揺れモノの設定は取り除く（アプリで VRM の計算と二重に動かないように）。元に戻すには Undo を使う
/// </summary>
public static class CompanionVrmSpringBoneConverter
{
    const string MenuPath = "GameObject/Matie.companion/VRM の揺れモノを変換";

    [MenuItem(MenuPath, false, 21)]
    static void ConvertSelected()
    {
        var instance = FindInstance(Selection.activeGameObject);
        if (instance == null) return;

        int springs = instance.SpringBone.Springs.Count;
        if (!EditorUtility.DisplayDialog("VRM の揺れモノを変換",
                $"{instance.name} の VRM の揺れモノ（{springs} 個）を SDK の揺れモノに変換し、VRM の揺れモノの設定を取り除きます。\n元に戻すには Undo を使います。",
                "変換する", "キャンセル"))
        {
            return;
        }

        var skipped = new List<string>();
        var result = Convert(instance, skipped);

        var message = new StringBuilder($"揺れモノを {result.Count} 個作りました。");
        if (skipped.Count > 0)
        {
            message.AppendLine();
            message.AppendLine("変換できなかったもの（SDK は球とカプセルだけ）:");
            foreach (var item in skipped) message.AppendLine($"・{item}");
        }
        EditorUtility.DisplayDialog("VRM の揺れモノを変換", message.ToString(), "OK");
    }

    [MenuItem(MenuPath, true)]
    static bool CanConvertSelected()
    {
        var instance = FindInstance(Selection.activeGameObject);
        return instance != null && instance.SpringBone.Springs.Count > 0;
    }

    static Vrm10Instance FindInstance(GameObject selected)
    {
        if (selected == null) return null;
        var instance = selected.GetComponentInParent<Vrm10Instance>(true);
        return instance != null ? instance : selected.GetComponentInChildren<Vrm10Instance>(true);
    }

    /// <summary>
    /// 変換する。揺れモノはキャラクターのルート（CompanionDescripter があればそこ、なければ Vrm10Instance）に付ける。
    /// 変換できなかったコライダー（平面・内側）は skipped に足す
    /// </summary>
    public static List<CompanionSpringBone> Convert(Vrm10Instance instance, List<string> skipped)
    {
        var created = new List<CompanionSpringBone>();
        if (instance == null) return created;

        Undo.SetCurrentGroupName("VRM の揺れモノを変換");
        int undoGroup = Undo.GetCurrentGroup();

        var descriptor = instance.GetComponentInParent<CompanionDescripter>(true);
        var owner = descriptor != null ? descriptor.gameObject : instance.gameObject;

        var colliders = new Dictionary<VRM10SpringBoneCollider, CompanionSpringBoneCollider>();
        var groups = new Dictionary<VRM10SpringBoneColliderGroup, CompanionSpringBoneColliderGroup>();

        foreach (var vrmGroup in instance.SpringBone.ColliderGroups)
        {
            if (vrmGroup == null || groups.ContainsKey(vrmGroup)) continue;

            var group = Undo.AddComponent<CompanionSpringBoneColliderGroup>(vrmGroup.gameObject);
            group.groupName = vrmGroup.Name;
            foreach (var vrmCollider in vrmGroup.Colliders)
            {
                var collider = ConvertCollider(vrmCollider, colliders, skipped);
                if (collider != null) group.colliders.Add(collider);
            }
            groups[vrmGroup] = group;
        }

        foreach (var vrmSpring in instance.SpringBone.Springs)
        {
            var spring = Undo.AddComponent<CompanionSpringBone>(owner);
            spring.springName = vrmSpring.Name ?? "";
            foreach (var vrmJoint in vrmSpring.Joints)
            {
                if (vrmJoint == null) continue;
                spring.joints.Add(new CompanionSpringBone.Joint
                {
                    transform = vrmJoint.transform,
                    stiffness = vrmJoint.m_stiffnessForce,
                    gravityPower = vrmJoint.m_gravityPower,
                    gravityDir = vrmJoint.m_gravityDir,
                    dragForce = vrmJoint.m_dragForce,
                    hitRadius = vrmJoint.m_jointRadius,
                });
            }
            foreach (var vrmGroup in vrmSpring.ColliderGroups)
            {
                if (vrmGroup != null && groups.TryGetValue(vrmGroup, out var group)) spring.colliderGroups.Add(group);
            }
            created.Add(spring);
        }

        RemoveVrmSpringBones(instance);
        Undo.CollapseUndoOperations(undoGroup);
        return created;
    }

    static CompanionSpringBoneCollider ConvertCollider(VRM10SpringBoneCollider vrmCollider,
        Dictionary<VRM10SpringBoneCollider, CompanionSpringBoneCollider> converted, List<string> skipped)
    {
        if (vrmCollider == null) return null;
        if (converted.TryGetValue(vrmCollider, out var existing)) return existing;

        CompanionSpringBoneColliderShape shape;
        switch (vrmCollider.ColliderType)
        {
            case VRM10SpringBoneColliderTypes.Sphere:
                shape = CompanionSpringBoneColliderShape.Sphere;
                break;
            case VRM10SpringBoneColliderTypes.Capsule:
                shape = CompanionSpringBoneColliderShape.Capsule;
                break;
            default:
                skipped.Add($"{vrmCollider.name}（{vrmCollider.ColliderType}）");
                converted[vrmCollider] = null;
                return null;
        }

        var collider = Undo.AddComponent<CompanionSpringBoneCollider>(vrmCollider.gameObject);
        collider.shape = shape;
        collider.offset = vrmCollider.Offset;
        collider.radius = vrmCollider.Radius;
        collider.tail = vrmCollider.Tail;
        converted[vrmCollider] = collider;
        return collider;
    }

    /// <summary>VRM の揺れモノの設定を取り除く（Vrm10Instance の一覧を空にし、関節・コライダー・グループのコンポーネントを外す）</summary>
    static void RemoveVrmSpringBones(Vrm10Instance instance)
    {
        Undo.RecordObject(instance, "VRM の揺れモノを取り除く");
        instance.SpringBone.Springs.Clear();
        instance.SpringBone.ColliderGroups.Clear();
        EditorUtility.SetDirty(instance);

        foreach (var joint in instance.GetComponentsInChildren<VRM10SpringBoneJoint>(true)) Undo.DestroyObjectImmediate(joint);
        foreach (var group in instance.GetComponentsInChildren<VRM10SpringBoneColliderGroup>(true)) Undo.DestroyObjectImmediate(group);
        foreach (var collider in instance.GetComponentsInChildren<VRM10SpringBoneCollider>(true)) Undo.DestroyObjectImmediate(collider);
    }
}
