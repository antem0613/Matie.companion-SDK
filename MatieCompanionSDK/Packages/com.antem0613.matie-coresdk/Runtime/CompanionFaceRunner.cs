using System;
using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 表情とリップシンクをシェイプキーで出す（アニメーションのあと、LateUpdate で）。アプリとエミュレーターがキャラクターのルートに付ける。
    /// <list type="bullet">
    /// <item>表情: <see cref="SetEmotion"/> の強さで、各感情の表情を混ぜる（強さ × シェイプキーの値を足す）</item>
    /// <item>口: <see cref="SetLipSync"/> の声の大きさと母音の割合で、各母音の口の形を混ぜる</item>
    /// </list>
    /// 同じシェイプキーに表情と口の両方がかかるときは足し合わせ、0〜100 に収める。
    /// ここで動かすシェイプキーは毎フレーム書き直すので、アニメーターで同じシェイプキーを動かしても効かない（DesktopAgent の spec/sdk.md §2.8）
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public class CompanionFaceRunner : MonoBehaviour
    {
        /// <summary>表情が切り替わるなめらかさ（時定数・秒）</summary>
        public const float DefaultEmotionSmoothing = 0.12f;

        /// <summary>口の形が変わるなめらかさ（時定数・秒）</summary>
        public const float DefaultLipSyncSmoothing = 0.04f;

        public const float MaxShapeWeight = 100f;

        public float emotionSmoothing = DefaultEmotionSmoothing;
        public float lipSyncSmoothing = DefaultLipSyncSmoothing;

        sealed class Channel
        {
            public SkinnedMeshRenderer Renderer;
            public int Index;
            public float Initial;
            public float Value;
        }

        struct Binding
        {
            public int Channel;
            public float Weight;
        }

        readonly List<Channel> _channels = new List<Channel>();
        readonly List<Binding>[] _emotionBindings = new List<Binding>[CompanionEmotions.All.Length];
        readonly List<Binding>[] _phonemeBindings = new List<Binding>[CompanionLipSyncPhonemes.All.Length];
        readonly float[] _emotionTarget = new float[CompanionEmotions.All.Length];
        readonly float[] _emotionCurrent = new float[CompanionEmotions.All.Length];
        readonly float[] _phonemeTarget = new float[CompanionLipSyncPhonemes.All.Length];
        readonly float[] _phonemeCurrent = new float[CompanionLipSyncPhonemes.All.Length];

        public bool HasExpressions { get; private set; }
        public bool HasLipSync { get; private set; }

        /// <summary>今向かっている感情の強さ（<see cref="CompanionEmotionScores.Normalized"/> したもの）</summary>
        public CompanionEmotionScores TargetEmotion { get; private set; } = CompanionEmotionScores.Single(CompanionEmotions.Neutral);

        /// <summary>動かすシェイプキーの数</summary>
        public int ChannelCount => _channels.Count;

        /// <summary>
        /// データから組み立てる。今のシェイプキーの値を、表情も口も付けていないときの値にする。見つからないもの（オブジェクト・シェイプキー・感情・母音の名前）は warnings に足す
        /// </summary>
        public void Initialize(CompanionFaceData data, List<string> warnings = null)
        {
            RestoreInitial();
            _channels.Clear();
            for (int i = 0; i < _emotionBindings.Length; i++) _emotionBindings[i] = new List<Binding>();
            for (int i = 0; i < _phonemeBindings.Length; i++) _phonemeBindings[i] = new List<Binding>();
            Array.Clear(_emotionCurrent, 0, _emotionCurrent.Length);
            Array.Clear(_phonemeCurrent, 0, _phonemeCurrent.Length);
            Array.Clear(_phonemeTarget, 0, _phonemeTarget.Length);
            SetEmotion(null);

            if (data != null)
            {
                if (data.expressions != null)
                {
                    foreach (var expression in data.expressions)
                    {
                        if (expression == null) continue;
                        int index = CompanionEmotions.IndexOf(expression.emotion);
                        if (index < 0)
                        {
                            warnings?.Add($"unknown emotion '{expression.emotion}'");
                            continue;
                        }
                        AddBindings(_emotionBindings[index], expression.shapes, warnings);
                    }
                }

                if (data.lipSync != null)
                {
                    foreach (var shape in data.lipSync)
                    {
                        if (shape == null) continue;
                        int index = PhonemeIndex(shape.phoneme);
                        if (index < 0)
                        {
                            warnings?.Add($"unknown phoneme '{shape.phoneme}'");
                            continue;
                        }
                        AddBindings(_phonemeBindings[index], shape.shapes, warnings);
                    }
                }
            }

            HasExpressions = Array.Exists(_emotionBindings, b => b.Count > 0);
            HasLipSync = Array.Exists(_phonemeBindings, b => b.Count > 0);
        }

        void AddBindings(List<Binding> bindings, List<CompanionBlendShapeWeight> shapes, List<string> warnings)
        {
            if (shapes == null) return;
            foreach (var shape in shapes)
            {
                if (shape == null) continue;
                int channel = FindOrAddChannel(shape, warnings);
                if (channel >= 0) bindings.Add(new Binding { Channel = channel, Weight = Mathf.Clamp(shape.weight, 0f, MaxShapeWeight) });
            }
        }

        int FindOrAddChannel(CompanionBlendShapeWeight shape, List<string> warnings)
        {
            var target = CompanionObjectPath.Find(transform, shape.rendererPath ?? string.Empty);
            var renderer = target != null ? target.GetComponent<SkinnedMeshRenderer>() : null;
            if (renderer == null || renderer.sharedMesh == null)
            {
                warnings?.Add(target == null ? $"object not found: {shape.rendererPath}" : $"no SkinnedMeshRenderer with a mesh: {shape.rendererPath}");
                return -1;
            }

            int index = renderer.sharedMesh.GetBlendShapeIndex(shape.blendShape ?? string.Empty);
            if (index < 0)
            {
                warnings?.Add($"blend shape not found: {shape.rendererPath} / {shape.blendShape}");
                return -1;
            }

            for (int i = 0; i < _channels.Count; i++)
            {
                if (_channels[i].Renderer == renderer && _channels[i].Index == index) return i;
            }

            float initial = renderer.GetBlendShapeWeight(index);
            _channels.Add(new Channel { Renderer = renderer, Index = index, Initial = initial, Value = initial });
            return _channels.Count - 1;
        }

        static int PhonemeIndex(string phoneme)
        {
            if (string.IsNullOrWhiteSpace(phoneme)) return -1;
            string trimmed = phoneme.Trim();
            for (int i = 0; i < CompanionLipSyncPhonemes.All.Length; i++)
            {
                if (string.Equals(CompanionLipSyncPhonemes.All[i], trimmed, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        /// <summary>表情を感情の強さに向けて変える。null なら neutral（無表情）に戻す</summary>
        public void SetEmotion(CompanionEmotionScores scores)
        {
            var normalized = (scores ?? CompanionEmotionScores.Single(CompanionEmotions.Neutral)).Normalized();
            TargetEmotion = normalized;
            for (int i = 0; i < CompanionEmotions.All.Length; i++) _emotionTarget[i] = normalized.Get(CompanionEmotions.All[i]);
        }

        /// <summary>表情を neutral（無表情）に戻す</summary>
        public void ResetEmotion() => SetEmotion(null);

        /// <summary>
        /// 口の形を、声の大きさ（0〜1）と母音の割合（音素の名前 → 0〜1。同じ名前は足す。A・I・U・E・O 以外は使わない）に向けて変える
        /// </summary>
        public void SetLipSync(float volume, IEnumerable<KeyValuePair<string, float>> ratios)
        {
            Array.Clear(_phonemeTarget, 0, _phonemeTarget.Length);
            if (ratios == null) return;

            float level = Mathf.Clamp01(volume);
            foreach (var pair in ratios)
            {
                int index = PhonemeIndex(pair.Key);
                if (index >= 0) _phonemeTarget[index] += pair.Value;
            }
            for (int i = 0; i < _phonemeTarget.Length; i++) _phonemeTarget[i] = level * Mathf.Clamp01(_phonemeTarget[i]);
        }

        /// <summary>口を閉じる（話し終えたとき）</summary>
        public void StopLipSync()
        {
            Array.Clear(_phonemeTarget, 0, _phonemeTarget.Length);
        }

        /// <summary>シェイプキーの今の値（テスト用）。動かしていないものは -1</summary>
        public float GetChannelValue(SkinnedMeshRenderer renderer, string blendShape)
        {
            if (renderer == null || renderer.sharedMesh == null) return -1f;
            int index = renderer.sharedMesh.GetBlendShapeIndex(blendShape);
            foreach (var channel in _channels)
            {
                if (channel.Renderer == renderer && channel.Index == index) return channel.Value;
            }
            return -1f;
        }

        void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        /// <summary>dt 秒ぶん目標に近づけて、シェイプキーに書く</summary>
        public void Step(float dt)
        {
            if (_channels.Count == 0) return;

            Approach(_emotionCurrent, _emotionTarget, dt, emotionSmoothing);
            Approach(_phonemeCurrent, _phonemeTarget, dt, lipSyncSmoothing);

            foreach (var channel in _channels) channel.Value = channel.Initial;
            Accumulate(_emotionBindings, _emotionCurrent);
            Accumulate(_phonemeBindings, _phonemeCurrent);

            foreach (var channel in _channels)
            {
                if (channel.Renderer == null) continue;
                channel.Value = Mathf.Clamp(channel.Value, 0f, MaxShapeWeight);
                channel.Renderer.SetBlendShapeWeight(channel.Index, channel.Value);
            }
        }

        static void Approach(float[] current, float[] target, float dt, float smoothing)
        {
            float blend = smoothing <= 0f || dt <= 0f ? (dt <= 0f ? 0f : 1f) : 1f - Mathf.Exp(-dt / smoothing);
            for (int i = 0; i < current.Length; i++)
            {
                current[i] = Mathf.Lerp(current[i], target[i], blend);
                if (Mathf.Abs(current[i] - target[i]) < 1e-4f) current[i] = target[i];
            }
        }

        void Accumulate(List<Binding>[] bindings, float[] strengths)
        {
            for (int i = 0; i < bindings.Length; i++)
            {
                float strength = strengths[i];
                if (strength <= 0f || bindings[i] == null) continue;
                foreach (var binding in bindings[i]) _channels[binding.Channel].Value += binding.Weight * strength;
            }
        }

        void RestoreInitial()
        {
            foreach (var channel in _channels)
            {
                if (channel.Renderer != null) channel.Renderer.SetBlendShapeWeight(channel.Index, channel.Initial);
                channel.Value = channel.Initial;
            }
        }

        void OnDisable()
        {
            RestoreInitial();
        }
    }
}
