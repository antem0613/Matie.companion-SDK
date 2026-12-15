using System;
using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 揺れモノ 1 つ（髪の房・アクセサリー・しっぽなど。DesktopAgent の spec/sdk.md §2.7）。関節を根元から順に並べる。最後の関節は先端で、それ自体は回らない。
/// 値の意味は VRM 1.0 の SpringBone と同じ。アプリではアニメーションを無視し、初めの姿勢を基準に揺れだけで動く。
/// エクスポート時に companion_data に書き、このコンポーネントは取り除く（キャラクターのルートなど、どこに付けてもよい）
/// </summary>
[AddComponentMenu("Matie.companion/Spring Bone")]
public class CompanionSpringBone : MonoBehaviour, ICompanionDataWriter
{
    [Serializable]
    public class Joint
    {
        public Transform transform;

        [Tooltip("初めの向きに戻ろうとする強さ")]
        public float stiffness = 1f;

        [Tooltip("重力の強さ（0 で重力なし）")]
        public float gravityPower = 0f;

        [Tooltip("重力の向き（ワールド）")]
        public Vector3 gravityDir = Vector3.down;

        [Tooltip("動きを弱める強さ（0〜1。1 で慣性なし）"), Range(0f, 1f)]
        public float dragForce = 0.4f;

        [Tooltip("コライダーとの当たりの半径（キャラクターの拡大率 1 のときのワールドの長さ）")]
        public float hitRadius = 0.02f;
    }

    public string springName = "";

    [Tooltip("キャラクターのウィンドウが動いたとき（ドラッグ・歩き・落下）に揺れる強さ。0 なら揺れない、1 で実際に動いたのと同じだけ揺れる")]
    [Min(0f)]
    public float windowForce = 1f;

    public List<Joint> joints = new List<Joint>();
    public List<CompanionSpringBoneColliderGroup> colliderGroups = new List<CompanionSpringBoneColliderGroup>();

    string DisplayName => !string.IsNullOrWhiteSpace(springName) ? springName : name;

    public void WriteTo(CompanionDataWriteContext context)
    {
        string owner = $"CompanionSpringBone '{DisplayName}'";

        var validJoints = new List<Joint>();
        foreach (var joint in joints)
        {
            if (joint != null && joint.transform != null) validJoints.Add(joint);
        }

        if (validJoints.Count < 2)
        {
            context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnSpringTooShort, owner, isError: false));
            return;
        }

        var spring = new CompanionSpringData { name = DisplayName, windowForce = windowForce };
        for (int i = 0; i < validJoints.Count; i++)
        {
            var joint = validJoints[i];
            if (!context.TryGetPath(joint.transform, owner, out var path)) return;

            if (i > 0 && joint.transform.parent != validJoints[i - 1].transform)
            {
                context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnSpringJointNotChild,
                    $"{owner}: {joint.transform.name}", isError: false));
            }

            spring.joints.Add(new CompanionSpringJointData
            {
                path = path,
                stiffness = joint.stiffness,
                gravityPower = joint.gravityPower,
                gravityDir = joint.gravityDir,
                dragForce = joint.dragForce,
                hitRadius = joint.hitRadius,
            });
        }

        foreach (var group in colliderGroups)
        {
            if (group == null) continue;
            if (!TryGetGroupIndex(context, group, out int index)) return;
            if (!spring.colliderGroups.Contains(index)) spring.colliderGroups.Add(index);
        }

        context.Data.springBone.springs.Add(spring);
    }

    /// <summary>コライダーのグループを companion_data に書き（まだなら）、その番号を返す。キャラクターの外のコライダーがあれば false</summary>
    static bool TryGetGroupIndex(CompanionDataWriteContext context, CompanionSpringBoneColliderGroup group, out int index)
    {
        if (context.Indices.TryGetValue(group, out index)) return true;

        var data = new CompanionSpringBoneColliderGroupData { name = !string.IsNullOrWhiteSpace(group.groupName) ? group.groupName : group.name };
        foreach (var collider in group.colliders)
        {
            if (collider == null) continue;
            if (!context.TryGetPath(collider.transform, $"CompanionSpringBoneColliderGroup '{data.name}'", out var path)) return false;
            data.colliders.Add(collider.ToData(path));
        }

        var groups = context.Data.springBone.colliderGroups;
        index = groups.Count;
        groups.Add(data);
        context.Indices[group] = index;
        return true;
    }

    /// <summary>
    /// 根元の骨から、子を 1 つずつたどって関節を並べ直す（子が複数あれば最初の子）。強さなどは今の最初の関節の値（なければ既定値）を使う
    /// </summary>
    public void FillJointsFrom(Transform rootBone)
    {
        var template = joints.Count > 0 && joints[0] != null ? joints[0] : new Joint();
        joints.Clear();
        for (var current = rootBone; current != null; current = current.childCount > 0 ? current.GetChild(0) : null)
        {
            joints.Add(new Joint
            {
                transform = current,
                stiffness = template.stiffness,
                gravityPower = template.gravityPower,
                gravityDir = template.gravityDir,
                dragForce = template.dragForce,
                hitRadius = template.hitRadius,
            });
        }
    }

    /// <summary>キャラクターのルート（CompanionDescripter）の拡大率。見つからなければ 1</summary>
    public static float FindRootScale(Transform transform)
    {
        var descriptor = transform.GetComponentInParent<CompanionDescripter>(true);
        return descriptor != null ? Mathf.Abs(descriptor.transform.lossyScale.x) : 1f;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        float scale = FindRootScale(transform);
        Transform previous = null;
        foreach (var joint in joints)
        {
            if (joint == null || joint.transform == null) continue;

            Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.9f);
            Gizmos.DrawWireSphere(joint.transform.position, joint.hitRadius * scale);
            if (previous != null) Gizmos.DrawLine(previous.position, joint.transform.position);
            previous = joint.transform;
        }

        foreach (var group in colliderGroups)
        {
            if (group == null) continue;
            foreach (var collider in group.colliders)
            {
                if (collider != null) collider.DrawGizmo(new Color(1f, 0.6f, 0.2f, 0.6f));
            }
        }
    }
#endif
}
