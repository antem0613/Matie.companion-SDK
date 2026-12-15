using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// キャラクターのアニメーションの設定（spec/sdk.md §2.5）。キャラクターのルートに付ける。
/// 必須の状態ごとに中身（AnimatorController）を指定すると、エクスポート時に既定のコントローラーへ差し込んで
/// マージしたコントローラーを作り、バンドルに入れる。指定しなかった状態は、Humanoid では既定の中身、Generic では動きのない状態になる。
/// 抜ける遷移・合図・歩きのタグは SDK が足すので、作者は中身だけを作る。
/// 状態の動きの上には、ジェスチャー・表情のレイヤーを重ねられる（それぞれ AnimatorController のベースレイヤーを使う）。
/// このコンポーネント自体はバンドルに入れない（CompanionDescripter と同じ）
/// </summary>
[DisallowMultipleComponent]
public class CompanionAnimationSettings : MonoBehaviour, ICompanionAuthoring
{
    /// <summary>
    /// 1 つの状態の中身
    /// </summary>
    [System.Serializable]
    public class StateContent
    {
        [Tooltip("中身にする AnimatorController。ベースレイヤーの中身全体を差し込む。空なら既定の中身。" +
                 "行動が変わったときに見せる動き（立ち上がるなど）は、その状態に CompanionEndState を付けて、そこへ遷移を引く")]
        public RuntimeAnimatorController controller;

        public bool IsSet => controller != null;
    }

    /// <summary>
    /// 状態の動きの上に重ねるレイヤーの中身
    /// </summary>
    [System.Serializable]
    public class LayerContent
    {
        [Tooltip("レイヤーにする AnimatorController。ベースレイヤーの中身を、上書き（Override）・重み 1 のレイヤーとして足す。" +
                 "ベースレイヤーの設定のアバターマスクも使う。空ならレイヤーを作らない")]
        public RuntimeAnimatorController controller;

        public bool IsSet => controller != null;
    }

    [Header("行動の選び方")]
    [Tooltip("Enabled を有効にすると、行動の重み・待機と座りを続ける秒数・歩く距離（画面のピクセル）をこの値にする。無効ならアプリの既定値")]
    public CompanionActionSettings actions = new CompanionActionSettings();

    [Header("状態の中身")]
    public StateContent idle = new StateContent();
    public StateContent walk = new StateContent();
    public StateContent sit = new StateContent();
    public StateContent windowSit = new StateContent();
    public StateContent grabbed = new StateContent();
    public StateContent falling = new StateContent();
    public StateContent landing = new StateContent();

    [Header("レイヤー（ベース → ジェスチャー → 表情の順に重ねる）")]
    [Tooltip("手を振るなどの身振り。コントローラーのベースレイヤーのアバターマスクで、動かす部位を絞る")]
    public LayerContent gesture = new LayerContent();

    [Tooltip("表情。ブレンドシェイプだけを動かす（骨を動かすクリップはエクスポート時に注意が出る）")]
    public LayerContent expression = new LayerContent();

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
