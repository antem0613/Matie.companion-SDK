using Antem0613.MatieCoreSDK;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Tests
{
    /// <summary>
    /// 設定のコンポーネント（ICompanionDataWriter）のテスト用。指しているオブジェクトのパスを characterName に書く
    /// （Editor 専用のアセンブリのクラスはコンポーネントとして付けられないことがあるので、ランタイムのテストのアセンブリに置く）
    /// </summary>
    public class TestPathWriter : MonoBehaviour, ICompanionDataWriter
    {
        public Transform target;

        public void WriteTo(CompanionDataWriteContext context)
        {
            if (context.TryGetPath(target, nameof(TestPathWriter), out var path))
            {
                context.Data.characterName = path;
            }
        }
    }

    /// <summary>アプリにないスクリプト（作者が自分で書いたもの）の代わり。バンドルに残せない</summary>
    public class TestForeignBehaviour : MonoBehaviour
    {
    }
}
