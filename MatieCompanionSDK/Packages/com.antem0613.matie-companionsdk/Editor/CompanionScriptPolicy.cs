using System;
using System.Collections.Generic;
using System.Reflection;
using Antem0613.MatieCoreSDK;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

/// <summary>
/// バンドルに残してよいスクリプト（MonoBehaviour）の判定（DesktopAgent の spec/sdk.md §2.6）。
/// アプリにも同じものがあるのは、Unity 自身のパッケージと、SDK とアプリで版をそろえるパッケージ（spec/sdk.md §1.3）だけ。
/// それ以外（作者が Assets に置いたスクリプトなど）はアプリで Missing Script になるので、エクスポートを止める（SDK-CHAR-006）。
/// 設定のコンポーネント（<see cref="ICompanionAuthoring"/>）はエクスポート時に取り除くので対象にしない
/// </summary>
public static class CompanionScriptPolicy
{
    /// <summary>Unity 自身のパッケージ以外で、アプリと版をそろえるパッケージ（spec/sdk.md §1.3 の表）</summary>
    public static readonly string[] AlignedPackages =
    {
        "com.antem0613.matie-coresdk",
        "com.vrmc.gltf",
        "com.vrmc.vrm",
        "com.hecomi.ulipsync",
    };

    /// <summary>そのスクリプトの型をバンドルに残してよいか</summary>
    public static bool IsAllowed(Type type)
    {
        if (type == null) return false;
        if (typeof(ICompanionAuthoring).IsAssignableFrom(type)) return true;

        var assembly = type.Assembly;
        //Unity のエンジンのモジュール（パッケージではない）
        if (assembly.GetName().Name.StartsWith("UnityEngine", StringComparison.Ordinal)) return true;

        var package = PackageInfo.FindForAssembly(assembly);
        return package != null && IsAllowedPackage(package.name);
    }

    public static bool IsAllowedPackage(string packageName)
    {
        if (string.IsNullOrEmpty(packageName)) return false;
        if (packageName.StartsWith("com.unity.", StringComparison.Ordinal)) return true;
        return Array.IndexOf(AlignedPackages, packageName) >= 0;
    }

    /// <summary>
    /// ルートの下（非アクティブを含む）で、バンドルに残せないスクリプトを探し、SDK-CHAR-006 を足す。足した数を返す。
    /// Missing Script（型が解決できないもの）は別に検出しているので数えない
    /// </summary>
    public static int CollectUnsupported(GameObject root, List<CharacterPackageIssue> issues)
    {
        if (root == null) return 0;

        int count = 0;
        foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) continue;

            var type = behaviour.GetType();
            if (IsAllowed(type)) continue;

            CompanionObjectPath.TryGetPath(root.transform, behaviour.transform, out string path);
            issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CharUnsupportedScript,
                $"{(string.IsNullOrEmpty(path) ? root.name : path)}: {type.FullName}"));
            count++;
        }
        return count;
    }
}
