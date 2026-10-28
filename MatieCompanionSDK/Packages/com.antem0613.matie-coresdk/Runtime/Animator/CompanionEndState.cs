using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 状態の中身の「終わりの状態」の印（spec/sdk.md §2.5）。この状態は、動きが終わったら中身を抜ける。
    /// 作者がほかの状態からこの状態へ引いた遷移は、行動が変わったときの遷移になる（条件は SDK が足す）。
    /// 立つ動きのように、行動が変わったときに見せる動きに付ける。中身の中にいくつ付けてもよい
    /// </summary>
    public class CompanionEndState : StateMachineBehaviour
    {
    }
}
