using System;
using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 表情とリップシンクを出す。アプリとエミュレーターがキャラクターのルートに付ける（DesktopAgent の spec/sdk.md §2.8）。
    /// <list type="bullet">
    /// <item>表情: <see cref="SetEmotion"/> の強さを、コントローラーの表情のレイヤー（<see cref="CompanionAnimatorParameters.EmotionLayer"/>）に渡す。
    /// レイヤーの重みはクリップのある感情の強さの合計、各感情のパラメーターはその中の割合（<see cref="ComputeEmotionWeights"/>）。
    /// クリップはアニメーターがループ再生する</item>
    /// <item>口: <see cref="SetLipSync"/> の声の大きさと母音の割合で、各母音の口の形（シェイプキー）を混ぜる。
    /// アニメーション（表情のクリップなど）のあとの値に足し、0〜100 に収める（LateUpdate）。
    /// 足す前の値は、毎フレームのはじめ（Update）にキャラクターを読み込んだときの値に戻すので、アニメーションで動かさないシェイプキーにも積み重ならない</item>
    /// </list>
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
        readonly List<Binding>[] _phonemeBindings = new List<Binding>[CompanionLipSyncPhonemes.All.Length];
        readonly float[] _emotionTarget = new float[CompanionEmotions.All.Length];
        readonly float[] _emotionCurrent = new float[CompanionEmotions.All.Length];
        readonly float[] _phonemeTarget = new float[CompanionLipSyncPhonemes.All.Length];
        readonly float[] _phonemeCurrent = new float[CompanionLipSyncPhonemes.All.Length];

        //表情: アニメーターの表情のレイヤーと、感情ごとのパラメーター（クリップのない感情は 0）
        Animator _animator;
        int _emotionLayer = -1;
        readonly int[] _emotionParameters = new int[CompanionEmotions.All.Length];
        readonly bool[] _hasEmotionClip = new bool[CompanionEmotions.All.Length];
        readonly float[] _emotionParameterValues = new float[CompanionEmotions.All.Length];

        public bool HasExpressions { get; private set; }
        public bool HasLipSync { get; private set; }

        /// <summary>今向かっている感情の強さ（<see cref="CompanionEmotionScores.Normalized"/> したもの）</summary>
        public CompanionEmotionScores TargetEmotion { get; private set; } = CompanionEmotionScores.Single(CompanionEmotions.Neutral);

        /// <summary>表情のレイヤーの今の重み（テスト・確認用）</summary>
        public float EmotionLayerWeight { get; private set; }

        /// <summary>口で動かすシェイプキーの数</summary>
        public int ChannelCount => _channels.Count;

        /// <summary>
        /// データとアニメーターから組み立てる。今のシェイプキーの値を、口を付けていないときの値にする。
        /// 表情は、データの emotions にあって、アニメーターのコントローラーに表情のレイヤーとその感情のパラメーターがあるものを出す（データに表情があるのにコントローラーにないときは warnings に足す）。
        /// 見つからないもの（オブジェクト・シェイプキー・感情・母音の名前）も warnings に足す
        /// </summary>
        public void Initialize(CompanionFaceData data, Animator animator, List<string> warnings = null)
        {
            RestoreInitial();
            _channels.Clear();
            for (int i = 0; i < _phonemeBindings.Length; i++) _phonemeBindings[i] = new List<Binding>();
            Array.Clear(_emotionCurrent, 0, _emotionCurrent.Length);
            Array.Clear(_phonemeCurrent, 0, _phonemeCurrent.Length);
            Array.Clear(_phonemeTarget, 0, _phonemeTarget.Length);
            SetEmotion(null);
            InitializeEmotions(data, animator, warnings);

            if (data?.lipSync != null)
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

            HasLipSync = Array.Exists(_phonemeBindings, b => b.Count > 0);
        }

        void InitializeEmotions(CompanionFaceData data, Animator animator, List<string> warnings)
        {
            _animator = animator;
            _emotionLayer = -1;
            Array.Clear(_hasEmotionClip, 0, _hasEmotionClip.Length);
            Array.Clear(_emotionParameterValues, 0, _emotionParameterValues.Length);
            EmotionLayerWeight = 0f;

            //クリップのある感情（データの記録）
            var listed = new bool[CompanionEmotions.All.Length];
            if (data?.emotions != null)
            {
                foreach (var emotion in data.emotions)
                {
                    int index = CompanionEmotions.IndexOf(emotion);
                    if (index < 0) warnings?.Add($"unknown emotion '{emotion}'");
                    else listed[index] = true;
                }
            }

            if (animator != null && animator.runtimeAnimatorController != null)
            {
                _emotionLayer = animator.GetLayerIndex(CompanionAnimatorParameters.EmotionLayer);
                if (_emotionLayer >= 0)
                {
                    var floats = new HashSet<string>();
                    foreach (var parameter in animator.parameters)
                    {
                        if (parameter.type == AnimatorControllerParameterType.Float) floats.Add(parameter.name);
                    }

                    for (int i = 0; i < CompanionEmotions.All.Length; i++)
                    {
                        string name = CompanionAnimatorParameters.EmotionParameter(CompanionEmotions.All[i]);
                        _emotionParameters[i] = Animator.StringToHash(name);
                        _hasEmotionClip[i] = listed[i] && floats.Contains(name);
                    }
                }
            }

            HasExpressions = _emotionLayer >= 0 && Array.IndexOf(_hasEmotionClip, true) >= 0;
            if (data != null && data.HasExpressions && !HasExpressions)
            {
                warnings?.Add($"the controller has no '{CompanionAnimatorParameters.EmotionLayer}' layer with emotion parameters. Expressions are disabled.");
            }
            ApplyEmotion();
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

        /// <summary>口のシェイプキーの今の値（テスト用）。動かしていないものは -1</summary>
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

        /// <summary>感情のパラメーターの今の値（テスト・確認用）。クリップのない感情は 0</summary>
        public float GetEmotionParameter(string emotion)
        {
            int index = CompanionEmotions.IndexOf(emotion);
            return index >= 0 ? _emotionParameterValues[index] : 0f;
        }

        void Update()
        {
            BeginFrame();
        }

        void LateUpdate()
        {
            Step(Time.deltaTime);
        }

        /// <summary>
        /// フレームのはじめ（アニメーションの前）に、口のシェイプキーを読み込んだときの値に戻す。アニメーションで動かすものは、このあとアニメーターが書く
        /// </summary>
        public void BeginFrame()
        {
            foreach (var channel in _channels)
            {
                if (channel.Renderer != null) channel.Renderer.SetBlendShapeWeight(channel.Index, channel.Initial);
            }
        }

        /// <summary>dt 秒ぶん目標に近づけて、表情をアニメーターに渡し、口をシェイプキーに書く（アニメーションのあと）</summary>
        public void Step(float dt)
        {
            Approach(_emotionCurrent, _emotionTarget, dt, emotionSmoothing);
            Approach(_phonemeCurrent, _phonemeTarget, dt, lipSyncSmoothing);
            ApplyEmotion();

            if (_channels.Count == 0) return;

            //アニメーションのあとの値（アニメーションで動かさないものは BeginFrame で戻した値）に、口を足す
            foreach (var channel in _channels)
            {
                channel.Value = channel.Renderer != null ? channel.Renderer.GetBlendShapeWeight(channel.Index) : channel.Initial;
            }
            for (int i = 0; i < _phonemeBindings.Length; i++)
            {
                float strength = _phonemeCurrent[i];
                if (strength <= 0f || _phonemeBindings[i] == null) continue;
                foreach (var binding in _phonemeBindings[i]) _channels[binding.Channel].Value += binding.Weight * strength;
            }

            foreach (var channel in _channels)
            {
                if (channel.Renderer == null) continue;
                channel.Value = Mathf.Clamp(channel.Value, 0f, MaxShapeWeight);
                channel.Renderer.SetBlendShapeWeight(channel.Index, channel.Value);
            }
        }

        void ApplyEmotion()
        {
            EmotionLayerWeight = ComputeEmotionWeights(_emotionCurrent, _hasEmotionClip, _emotionParameterValues);
            if (!HasExpressions || _animator == null || !_animator.isActiveAndEnabled) return;

            _animator.SetLayerWeight(_emotionLayer, EmotionLayerWeight);
            for (int i = 0; i < _emotionParameters.Length; i++)
            {
                if (_hasEmotionClip[i]) _animator.SetFloat(_emotionParameters[i], _emotionParameterValues[i]);
            }
        }

        /// <summary>
        /// 感情の強さ（<see cref="CompanionEmotions.All"/> の順）から、表情のレイヤーの重みと各感情のパラメーターを決める。
        /// 重みはクリップのある感情の強さの合計（0〜1）、パラメーターはその中の割合（合計 1。クリップのない感情は 0）。
        /// クリップのない感情（neutral など）の分はレイヤーが透けて、下のレイヤー（まばたきなど）がそのまま見える
        /// </summary>
        /// <returns>レイヤーの重み</returns>
        public static float ComputeEmotionWeights(IReadOnlyList<float> strengths, IReadOnlyList<bool> hasClip, float[] parameters)
        {
            float sum = 0f;
            for (int i = 0; i < strengths.Count; i++)
            {
                if (hasClip[i]) sum += Mathf.Max(0f, strengths[i]);
            }

            for (int i = 0; i < parameters.Length; i++)
            {
                parameters[i] = i < strengths.Count && hasClip[i] && sum > 0f ? Mathf.Max(0f, strengths[i]) / sum : 0f;
            }
            return Mathf.Clamp01(sum);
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
            if (HasExpressions && _animator != null && _animator.isActiveAndEnabled) _animator.SetLayerWeight(_emotionLayer, 0f);
        }
    }
}
