using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// キャラクターのアニメーションの設定（spec/sdk.md §2.5）。キャラクターのルートに付ける。
/// 必須の状態ごとに中身（AnimatorController）を指定すると、エクスポート時に既定のコントローラーへ差し込んで
/// マージしたコントローラーを作り、バンドルに入れる。指定しなかった状態は、Humanoid では既定の中身、Generic では動きのない状態になる。
/// 抜ける遷移・合図・歩きのタグは SDK が足すので、作者は中身だけを作る。
/// このコンポーネント自体はバンドルに入れない（CompanionDescripter と同じ）
/// </summary>
[DisallowMultipleComponent]
public class CompanionAnimationSettings : MonoBehaviour
{
    /// <summary>
    /// 1 つの状態の中身
    /// </summary>
    [System.Serializable]
    public class StateContent
    {
        [Tooltip("中身にする AnimatorController。ベースレイヤーの中身全体を差し込む。空なら既定の中身")]
        public RuntimeAnimatorController controller;

        [Tooltip("行動が変わったときに、この状態の動き（立ち上がるなど）を再生してから抜ける。空なら、すぐ抜ける")]
        public string endStateName = "";

        public bool IsSet => controller != null;
    }

    public StateContent idle = new StateContent();
    public StateContent walk = new StateContent();
    public StateContent sit = new StateContent();
    public StateContent windowSit = new StateContent();
    public StateContent grabbed = new StateContent();
    public StateContent falling = new StateContent();
    public StateContent landing = new StateContent();

    /// <summary>
    /// 状態の種類の中身を返す
    /// </summary>
    public StateContent Get(CompanionAnimatorState slot)
    {
        switch (slot)
        {
            case CompanionAnimatorState.Idle: return idle;
            case CompanionAnimatorState.Walk: return walk;
            case CompanionAnimatorState.Sit: return sit;
            case CompanionAnimatorState.WindowSit: return windowSit;
            case CompanionAnimatorState.Grabbed: return grabbed;
            case CompanionAnimatorState.Falling: return falling;
            case CompanionAnimatorState.Landing: return landing;
            default: return null;
        }
    }
}
