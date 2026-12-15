using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// SDK だけで使う設定のコンポーネント（オーサリング用）の印。エクスポート時にプレハブから取り除き、バンドルに入れない
/// （アプリには型がないため。DesktopAgent の spec/sdk.md §2.6）。
/// 中身を companion_data に書くものは <see cref="ICompanionDataWriter"/> を実装する
/// </summary>
public interface ICompanionAuthoring
{
}

/// <summary>
/// 設定を <see cref="CompanionCharacterData"/> に書くコンポーネント。エクスポーターとエミュレーターが同じ <see cref="CompanionAuthoring.WriteAll"/> で呼ぶ
/// </summary>
public interface ICompanionDataWriter : ICompanionAuthoring
{
    void WriteTo(CompanionDataWriteContext context);
}

/// <summary>
/// <see cref="ICompanionDataWriter.WriteTo"/> に渡すもの。キャラクターのルート、書き込み先のデータ、見つかった問題の一覧
/// </summary>
public class CompanionDataWriteContext
{
    public Transform Root { get; }
    public CompanionCharacterData Data { get; }
    public List<CharacterPackageIssue> Issues { get; }

    /// <summary>
    /// 書き込み中に、コンポーネントなどに振った番号（例: 揺れモノのコライダーのグループ → companion_data の中の番号）。
    /// 複数のコンポーネントが同じものを指すとき、二重に書かないために使う
    /// </summary>
    public Dictionary<object, int> Indices { get; } = new Dictionary<object, int>();

    public CompanionDataWriteContext(Transform root, CompanionCharacterData data, List<CharacterPackageIssue> issues)
    {
        Root = root;
        Data = data;
        Issues = issues ?? new List<CharacterPackageIssue>();
    }

    /// <summary>
    /// 設定が指すオブジェクトを、ルートからのパスにする。キャラクターの外なら SDK-CHAR-007（エラー）で false。
    /// パスで一意に表せなければ SDK-WARN-017（警告）を足して、パスは返す。owner は問題の説明に使う（例: "SpeechBubbleAnchor"）
    /// </summary>
    public bool TryGetPath(Transform target, string owner, out string path)
    {
        if (!CompanionObjectPath.TryGetPath(Root, target, out path))
        {
            Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CharReferenceOutside,
                $"{owner}: {(target != null ? target.name : "(none)")}"));
            return false;
        }

        if (!CompanionObjectPath.IsUnique(Root, target))
        {
            Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnAmbiguousObjectPath, $"{owner}: {path}", isError: false));
        }
        return true;
    }
}

/// <summary>
/// 設定のコンポーネントをまとめて扱う（エクスポーターとエミュレーターで共有する）
/// </summary>
public static class CompanionAuthoring
{
    /// <summary>
    /// ルートの下（非アクティブを含む）の <see cref="ICompanionDataWriter"/> に、ヒエラルキーの順でデータを書かせる
    /// </summary>
    public static void WriteAll(GameObject root, CompanionCharacterData data, List<CharacterPackageIssue> issues)
    {
        if (root == null || data == null) return;

        var context = new CompanionDataWriteContext(root.transform, data, issues);
        foreach (var writer in root.GetComponentsInChildren<ICompanionDataWriter>(true))
        {
            writer.WriteTo(context);
        }
    }

    /// <summary>ルートの下（非アクティブを含む）の設定のコンポーネントを取り除く。取り除いた数を返す</summary>
    public static int RemoveAll(GameObject root)
    {
        if (root == null) return 0;

        int count = 0;
        foreach (var component in root.GetComponentsInChildren<Component>(true))
        {
            if (component is ICompanionAuthoring)
            {
                Object.DestroyImmediate(component, true);
                count++;
            }
        }
        return count;
    }
}
