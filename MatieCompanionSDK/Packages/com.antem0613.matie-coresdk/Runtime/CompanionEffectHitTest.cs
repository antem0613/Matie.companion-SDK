using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// クリックの当たり判定から、エフェクトの描画を除く（DesktopAgent の spec/sdk.md §2.7。アプリとエミュレーターで使う）。
    /// 当たり判定は描いた画像の不透明な画素で行うが、エフェクトの部分はクリックを裏に通したい。
    /// そこで、カーソルのある 1 画素だけを、エフェクトのレンダラーを消してもう一度描き、その不透明度を見る。
    /// エフェクトが見えていないときは描き直さない（<see cref="HasVisibleEffects"/>）
    /// </summary>
    public class CompanionEffectHitTest
    {
        readonly List<Renderer> _effectRenderers = new List<Renderer>();
        Camera _camera;
        RenderTexture _target;
        Texture2D _reader;

        /// <summary>エフェクトのレンダラーの数</summary>
        public int RendererCount => _effectRenderers.Count;

        /// <summary>
        /// アニメーターの状態に置いた <see cref="CompanionEffectState"/> が指すオブジェクトの下のレンダラーを、エフェクトとして集める。
        /// コントローラーを設定して、アニメーターが有効になってから呼ぶ
        /// </summary>
        public void CollectFrom(Animator animator)
        {
            _effectRenderers.Clear();
            if (animator == null) return;

            var paths = new HashSet<string>();
            foreach (var state in animator.GetBehaviours<CompanionEffectState>())
            {
                if (state?.effects == null) continue;
                foreach (var entry in state.effects)
                {
                    if (entry != null) paths.Add(entry.path ?? "");
                }
            }

            foreach (var path in paths)
            {
                var target = CompanionObjectPath.Find(animator.transform, path);
                if (target == null) continue;
                foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
                {
                    if (!_effectRenderers.Contains(renderer)) _effectRenderers.Add(renderer);
                }
            }
        }

        /// <summary>エフェクトのレンダラーを足す（アニメーターの状態によらないエフェクトやテスト用）</summary>
        public void AddRenderers(IEnumerable<Renderer> renderers)
        {
            foreach (var renderer in renderers)
            {
                if (renderer != null && !_effectRenderers.Contains(renderer)) _effectRenderers.Add(renderer);
            }
        }

        /// <summary>見えているエフェクトがあるか（描き直しが要るか）</summary>
        public bool HasVisibleEffects
        {
            get
            {
                foreach (var renderer in _effectRenderers)
                {
                    if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.isVisible) return true;
                }
                return false;
            }
        }

        /// <summary>
        /// source のカメラで、画素 (x, y)（左下が原点）をエフェクトなしで描いたときの不透明度を求める。
        /// width・height は source の描画先の大きさ（画面ならウィンドウの大きさ）
        /// </summary>
        public bool TryReadAlphaWithoutEffects(Camera source, int x, int y, int width, int height, out float alpha)
        {
            alpha = 0f;
            if (source == null || width <= 0 || height <= 0) return false;

            EnsureResources();
            _camera.CopyFrom(source);
            _camera.targetTexture = _target;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.rect = new Rect(0f, 0f, 1f, 1f);
            _camera.enabled = false;
            _camera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            _camera.projectionMatrix = PixelProjection(source.projectionMatrix, x, y, width, height);

            var hidden = new List<Renderer>();
            foreach (var renderer in _effectRenderers)
            {
                if (renderer == null || renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                hidden.Add(renderer);
            }

            var previous = RenderTexture.active;
            try
            {
                _camera.Render();
                RenderTexture.active = _target;
                _reader.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                alpha = _reader.GetPixel(0, 0).a;
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                foreach (var renderer in hidden)
                {
                    if (renderer != null) renderer.forceRenderingOff = false;
                }
            }
        }

        /// <summary>
        /// 射影行列を、画素 (x, y) の 1 画素だけが描画先いっぱいに広がるように変える（その画素の中心をクリップ空間の中心に移し、幅・高さ倍にする）
        /// </summary>
        public static Matrix4x4 PixelProjection(Matrix4x4 projection, int x, int y, int width, int height)
        {
            float centerX = (x + 0.5f) / width * 2f - 1f;
            float centerY = (y + 0.5f) / height * 2f - 1f;
            return Matrix4x4.Scale(new Vector3(width, height, 1f))
                * Matrix4x4.Translate(new Vector3(-centerX, -centerY, 0f))
                * projection;
        }

        void EnsureResources()
        {
            if (_camera == null)
            {
                var go = new GameObject("CompanionEffectHitTestCamera") { hideFlags = HideFlags.HideAndDontSave };
                _camera = go.AddComponent<Camera>();
                _camera.enabled = false;
            }
            if (_target == null)
            {
                _target = new RenderTexture(1, 1, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.HideAndDontSave };
                _target.Create();
            }
            if (_reader == null)
            {
                _reader = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            }
        }

        static void DestroySafe(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        /// <summary>作ったカメラ・テクスチャを捨てる</summary>
        public void Dispose()
        {
            if (_camera != null) DestroySafe(_camera.gameObject);
            if (_target != null)
            {
                _target.Release();
                DestroySafe(_target);
            }
            if (_reader != null) DestroySafe(_reader);
            _camera = null;
            _target = null;
            _reader = null;
        }
    }
}
