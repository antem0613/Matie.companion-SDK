using UnityEngine;

namespace Antem0613.MatieCoreSDK.Tests
{
    /// <summary>
    /// MatieCoreSDK の外の StateMachineBehaviour（作者が自分で書いたスクリプトの代わり）。差し込むときに取り除くことのテストに使う。
    /// Editor 専用のアセンブリのクラスは AddStateMachineBehaviour で付けられない（MonoScript が見つからない）ので、ランタイムのテストのアセンブリに置く
    /// </summary>
    public class ForeignStateMachineBehaviour : StateMachineBehaviour
    {
    }
}
