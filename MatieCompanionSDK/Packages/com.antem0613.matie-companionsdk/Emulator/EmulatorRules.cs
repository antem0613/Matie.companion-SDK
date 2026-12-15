using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>キャラクターの足元が乗っている面（アプリの GroundSurfaceType）</summary>
    public enum EmulatorSurface
    {
        None = 0,
        Taskbar = 1,
        WindowTop = 2,
    }

    /// <summary>地面の行動（アプリの GroundAction。値はアニメーターの GroundAction）</summary>
    public enum EmulatorGroundAction
    {
        Idle = Antem0613.MatieCoreSDK.CompanionAnimatorParameters.GroundActionIdle,
        Walk = Antem0613.MatieCoreSDK.CompanionAnimatorParameters.GroundActionWalk,
        Sit = Antem0613.MatieCoreSDK.CompanionAnimatorParameters.GroundActionSit,
    }

    /// <summary>足元の下にある着地先</summary>
    public struct EmulatorSupport
    {
        /// <summary>足元から着地先までの距離（下が正。ピクセル）</summary>
        public float Distance;
        public EmulatorSurface Surface;
        /// <summary>ウィンドウの上なら、そのウィンドウの番号（windows の添字）。それ以外は -1</summary>
        public int WindowIndex;
    }

    /// <summary>
    /// アプリの CompanionCharacter の計算のうち、OS に依らないもの（docs/sdk-emulator.md）。
    /// 座標は疑似デスクトップのピクセル（左上が原点、下が正。Win32 の RECT と同じ向き）。
    /// キャラクターの足元は、キャラクターのウィンドウの中心（アプリと同じ）
    /// </summary>
    public static class EmulatorRules
    {
        /// <summary>着地先にできるウィンドウの最小の幅・高さ（アプリの TryFindSupportWindow と同じ）</summary>
        public const float MinSupportWindowSize = 50f;

        /// <summary>
        /// 足元の下の着地先を探す（アプリの TryProbeSupportDistance・TryFindSupportWindow）。
        /// windows は手前から奥の順の、表示中のウィンドウ。手前のウィンドウに上端が隠れているウィンドウには着地しない。
        /// ウィンドウがなければタスクバーの上端（groundY）
        /// </summary>
        public static EmulatorSupport FindSupport(Vector2 feet, IReadOnlyList<Rect> windows, float groundY, float groundedPixels)
        {
            var result = new EmulatorSupport { Distance = groundY - feet.y, Surface = EmulatorSurface.Taskbar, WindowIndex = -1 };
            float tolerance = Mathf.Max(1f, groundedPixels);
            float bestGap = float.MaxValue;

            for (int i = 0; i < windows.Count; i++)
            {
                var rect = windows[i];
                if (rect.width < MinSupportWindowSize || rect.height < MinSupportWindowSize) continue;
                if (feet.x < rect.xMin || feet.x > rect.xMax) continue;
                if (IsTopEdgeHidden(windows, i, feet.x)) continue;

                float top = rect.yMin;
                if (top > groundY + tolerance) continue;

                float gap = top - feet.y;
                if (gap < -tolerance || gap >= bestGap) continue;

                bestGap = gap;
                result = new EmulatorSupport { Distance = gap, Surface = EmulatorSurface.WindowTop, WindowIndex = i };
            }

            return result;
        }

        /// <summary>
        /// ウィンドウの上端（足元の X の位置）が、手前のウィンドウに隠れているか（アプリの IsSupportOccluded に当たる）
        /// </summary>
        public static bool IsTopEdgeHidden(IReadOnlyList<Rect> windows, int index, float x)
        {
            var probe = new Vector2(x, windows[index].yMin + 1f);
            for (int i = 0; i < index; i++)
            {
                if (windows[i].Contains(probe)) return true;
            }
            return false;
        }

        /// <summary>落下の速さを 1 フレーム進める</summary>
        public static float NextFallSpeed(float speed, float gravity, float maxFallSpeed, float deltaTime)
        {
            return Mathf.Min(maxFallSpeed, speed + gravity * deltaTime);
        }

        /// <summary>
        /// 次の行動を重みで選ぶ。今の行動は選ばない。ウィンドウの上では座りだけ（アプリの GroundActionRules.PickNext と同じ）
        /// </summary>
        /// <param name="random01">0 以上 1 未満の乱数</param>
        public static EmulatorGroundAction PickNextAction(EmulatorGroundAction current, bool isOnWindow, float idleWeight, float walkWeight, float sitWeight,
            float random01)
        {
            if (isOnWindow) return EmulatorGroundAction.Sit;

            float idle = current == EmulatorGroundAction.Idle ? 0f : Mathf.Max(0f, idleWeight);
            float walk = current == EmulatorGroundAction.Walk ? 0f : Mathf.Max(0f, walkWeight);
            float sit = current == EmulatorGroundAction.Sit ? 0f : Mathf.Max(0f, sitWeight);
            float total = idle + walk + sit;

            if (total <= 0f) return EmulatorGroundAction.Idle;

            float roll = random01 * total;
            if (roll < idle) return EmulatorGroundAction.Idle;
            roll -= idle;
            if (roll < walk) return EmulatorGroundAction.Walk;
            if (sit > 0f) return EmulatorGroundAction.Sit;
            return walk > 0f ? EmulatorGroundAction.Walk : EmulatorGroundAction.Idle;
        }

        /// <summary>
        /// 歩く目的地を決める（アプリの PickWalkTargetX と同じ）。近すぎるなら反対向きのほうが遠ければ反対へ
        /// </summary>
        /// <param name="direction">-1 か 1</param>
        public static float PickWalkTargetX(float currentX, float minX, float maxX, float distance, int direction, float minDistance)
        {
            float targetX = Mathf.Clamp(currentX + distance * direction, minX, maxX);

            if (Mathf.Abs(targetX - currentX) < Mathf.Max(8f, minDistance * 0.5f))
            {
                float opposite = Mathf.Clamp(currentX - distance * direction, minX, maxX);
                if (Mathf.Abs(opposite - currentX) > Mathf.Abs(targetX - currentX)) targetX = opposite;
            }

            return targetX;
        }

        /// <summary>
        /// キャラクターのウィンドウの起動時の大きさ。アプリは 1000×1200 で起動を頼むが、起動時のウィンドウはモニターの大きさで抑えられる
        /// （1920×1080 のモニターで 999×1080。2026-10-29 にアプリのログで確認）。アプリはこれを拡大率の基準にし、描画の解像度もこのまま変えない
        /// </summary>
        public static Vector2 StartupWindowSize(Vector2 requested, Vector2 monitor)
        {
            return new Vector2(Mathf.Min(requested.x, monitor.x), Mathf.Min(requested.y, monitor.y));
        }

        /// <summary>
        /// キャラクターのウィンドウの大きさ。アプリは起動時の大きさに拡大率の 2 倍を掛けて SetWindowPos で頼み（TryResizeWindow）、
        /// 画面より大きくてもそのままの大きさになる（ログで確認）
        /// </summary>
        public static Vector2 CharacterWindowSize(Vector2 startupSize, float scale)
        {
            return startupSize * (scale * 2f);
        }

        /// <summary>
        /// 吹き出しの幅の上限（キャラクターのウィンドウの描画のピクセル）。吹き出しはウィンドウの外に出ないので、置ける側のうち広い側の、
        /// しっぽの先からウィンドウの端までの幅から余白を引いた幅までにし、長い文はそこで折り返す。
        /// 狭すぎるときも minWidth までは使い、ウィンドウの幅より広くはしない
        /// </summary>
        public static float MaxBubbleWidth(bool hasLeft, float leftSpace, bool hasRight, float rightSpace, float margin, float minWidth, float windowWidth)
        {
            float space = 0f;
            if (hasLeft) space = Mathf.Max(space, leftSpace);
            if (hasRight) space = Mathf.Max(space, rightSpace);
            float width = Mathf.Max(space - Mathf.Max(0f, margin), Mathf.Max(0f, minWidth));
            return Mathf.Min(width, Mathf.Max(1f, windowWidth));
        }
    }
}
