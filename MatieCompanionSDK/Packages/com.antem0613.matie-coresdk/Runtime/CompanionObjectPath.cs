using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// キャラクターの中のオブジェクトを、ルートからのヒエラルキーのパス（例: <c>Armature/Hips/Spine/Head</c>）で表す（DesktopAgent の spec/sdk.md §2.6）。
    /// SDK はエクスポート時に参照をパスにして <see cref="CompanionCharacterData"/> に書き、アプリはパスからオブジェクトを探す。
    /// ルート自身は空のパス。同じ名前の兄弟があると、探したときに最初のものになる（<see cref="IsUnique"/> で確かめる）
    /// </summary>
    public static class CompanionObjectPath
    {
        public const char Separator = '/';

        /// <summary>
        /// ルートから target までのパスを作る。target がルートの子孫（ルート自身を含む）でなければ false
        /// </summary>
        public static bool TryGetPath(Transform root, Transform target, out string path)
        {
            path = null;
            if (root == null || target == null) return false;

            var names = new List<string>();
            var current = target;
            while (current != null && current != root)
            {
                names.Add(current.name);
                current = current.parent;
            }

            if (current != root) return false;

            names.Reverse();
            path = string.Join(Separator.ToString(), names);
            return true;
        }

        /// <summary>
        /// パスのオブジェクトを探す。空のパスはルート自身。見つからなければ null。
        /// 各段で、名前の合う最初の子をたどる（<see cref="Transform.Find(string)"/> と同じ選び方）
        /// </summary>
        public static Transform Find(Transform root, string path)
        {
            if (root == null || path == null) return null;
            if (path.Length == 0) return root;

            var current = root;
            foreach (var name in path.Split(Separator))
            {
                current = FindChild(current, name);
                if (current == null) return null;
            }
            return current;
        }

        /// <summary>
        /// パスで target を一意に表せるか。ルートから target までのどこかに、同じ名前の兄弟がある・名前に区切りの文字が入っていると false
        /// （<see cref="Find"/> が別のオブジェクトを返しうる）
        /// </summary>
        public static bool IsUnique(Transform root, Transform target)
        {
            if (!TryGetPath(root, target, out _)) return false;

            for (var current = target; current != root; current = current.parent)
            {
                if (current.name.IndexOf(Separator) >= 0) return false;

                var parent = current.parent;
                for (int i = 0; i < parent.childCount; i++)
                {
                    var sibling = parent.GetChild(i);
                    if (sibling != current && sibling.name == current.name) return false;
                }
            }
            return true;
        }

        static Transform FindChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name) return child;
            }
            return null;
        }
    }
}
