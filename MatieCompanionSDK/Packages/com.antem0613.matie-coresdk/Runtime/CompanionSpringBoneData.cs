using System;
using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 揺れモノの設定（companion_data の schemaVersion 1.5 以降。DesktopAgent の spec/sdk.md §2.7）。
    /// 形は VRM 1.0 の SpringBone にそろえる（揺れモノ = 関節の並び。関節ごとの強さ。コライダーのグループ）。
    /// 長さ（関節の当たりの半径・コライダーの半径・強さで動く量）は、キャラクターのルートの拡大率 1 のときの値で書き、
    /// 計算のときにルートの拡大率を掛ける
    /// </summary>
    [Serializable]
    public class CompanionSpringBoneData
    {
        public List<CompanionSpringBoneColliderGroupData> colliderGroups = new List<CompanionSpringBoneColliderGroupData>();
        public List<CompanionSpringData> springs = new List<CompanionSpringData>();
    }

    /// <summary>揺れモノ 1 つ。関節を根元から順に並べる。最後の関節は先端で、それ自体は回らない</summary>
    [Serializable]
    public class CompanionSpringData
    {
        public string name = "";

        /// <summary>
        /// キャラクターのウィンドウが動いたとき（ドラッグ・歩き・落下）に揺れる強さ。0 なら揺れない、1 で実際に動いたのと同じだけ揺れる
        /// （ビルドでは、ウィンドウを動かしてもキャラクターは Unity の中で動かないため）
        /// </summary>
        public float windowForce = 1f;

        public List<CompanionSpringJointData> joints = new List<CompanionSpringJointData>();

        /// <summary>当たる相手のコライダーのグループ（<see cref="CompanionSpringBoneData.colliderGroups"/> の番号）</summary>
        public List<int> colliderGroups = new List<int>();
    }

    /// <summary>揺れモノの関節。値の意味は VRM 1.0 の SpringBone の関節と同じ</summary>
    [Serializable]
    public class CompanionSpringJointData
    {
        /// <summary>関節のオブジェクトの、ルートからのパス（<see cref="CompanionObjectPath"/>）</summary>
        public string path = "";

        /// <summary>初めの向きに戻ろうとする強さ</summary>
        public float stiffness = 1f;

        /// <summary>重力の強さ（0 で重力なし）</summary>
        public float gravityPower = 0f;

        /// <summary>重力の向き（ワールド）</summary>
        public Vector3 gravityDir = Vector3.down;

        /// <summary>動きを弱める強さ（0〜1。1 で慣性なし）</summary>
        public float dragForce = 0.4f;

        /// <summary>コライダーとの当たりの半径</summary>
        public float hitRadius = 0.02f;
    }

    /// <summary>コライダーのグループ</summary>
    [Serializable]
    public class CompanionSpringBoneColliderGroupData
    {
        public string name = "";
        public List<CompanionSpringBoneColliderData> colliders = new List<CompanionSpringBoneColliderData>();
    }

    public enum CompanionSpringBoneColliderShape
    {
        Sphere = 0,
        Capsule = 1,
    }

    /// <summary>コライダー。オブジェクトのローカル座標で、球（offset と radius）かカプセル（offset から tail まで）</summary>
    [Serializable]
    public class CompanionSpringBoneColliderData
    {
        /// <summary>コライダーのオブジェクトの、ルートからのパス</summary>
        public string path = "";

        public CompanionSpringBoneColliderShape shape = CompanionSpringBoneColliderShape.Sphere;
        public Vector3 offset;
        public float radius = 0.05f;

        /// <summary>カプセルのもう一方の端（ローカル座標）</summary>
        public Vector3 tail;
    }
}
