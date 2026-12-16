using System;
using Antem0613.MatieCoreSDK;
using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// アプリの CompanionCharacter の挙動を、疑似デスクトップの上で簡略化して再現する互換コンポーネント（docs/sdk-emulator.md）。
    /// アプリが OS のウィンドウを動かすところを、キャラクターのウィンドウ（疑似デスクトップの上の矩形）を動かす形にしている。
    /// キャラクターは専用のカメラで RenderTexture に描き、その矩形に表示する。足元はウィンドウの中心（アプリと同じ）。
    /// 値の既定はアプリの CompanionCharacter のシリアライズ値と同じにする。アプリの挙動を変えたら、ここと対応表も直す
    /// </summary>
    public class EmulatorCharacter : MonoBehaviour, ICharacterAnimationHost
    {
        [Serializable]
        public class ActionRange
        {
            public float weight;
            public float minRange;
            public float maxRange;

            public ActionRange(float weight, float minRange, float maxRange)
            {
                this.weight = weight;
                this.minRange = minRange;
                this.maxRange = maxRange;
            }
        }

        [Header("行動（アプリの idleAction・sitAction・walkAction）")]
        [SerializeField] ActionRange idleAction = new ActionRange(1f, 1.5f, 3.5f);
        [SerializeField] ActionRange sitAction = new ActionRange(1f, 2.0f, 4.5f);
        [SerializeField] ActionRange walkAction = new ActionRange(1f, 520f, 120f);

        [Header("落下（ピクセル）")]
        [SerializeField] float gravity = 2800f;
        [SerializeField] float groundedPixels = 0.5f;
        [SerializeField] float maxFallSpeed = 6000f;

        [Header("拡縮")]
        [SerializeField] float scrollMultiplier = 1f;
        [SerializeField] float scrollStep = 0.1f;
        [SerializeField] float maxScale = 3.0f;
        [SerializeField] float minScale = 0.3f;
        [SerializeField] float initialScale = 1.0f;

        [Header("歩き（ピクセル）")]
        [SerializeField] float walkReachThreshold = 2f;
        [SerializeField] float walkPadding = 120f;
        [SerializeField] float walkSpeed = 160f;

        [Header("アニメーター")]
        [SerializeField] float yOffsetBlendSeconds = 0.25f;
        [SerializeField] float stuckStateLoops = 2f;
        [SerializeField] float stateEnterMaxWaitSeconds = 60f;

        [Header("キャラクターのウィンドウ（アプリの起動時の大きさ・カメラ）")]
        //アプリが起動時に頼む大きさ（Constant.CharacterWindowWidth・Height）。実際はモニターの大きさで抑えられる
        [SerializeField] Vector2 baseWindowSize = new Vector2(1000f, 1200f);
        [SerializeField] float orthographicSize = 4f;
        //キャラクターのウィンドウの枠を、アプリの大きさに対してこの比にする（2026-10-29、ユーザーの指定で 1/2）。
        //カメラに写る範囲も同じ比にするので、キャラクターの大きさは変わらない
        [SerializeField] float windowSizeRatio = 0.5f;
        [SerializeField] float cameraDistance = 10f;
        [SerializeField] float dragThreshold = 5f;
        //カリングの判定に使う範囲を、写る範囲のこの倍にする。拡大して写る範囲からはみ出すと、
        //SkinnedMeshRenderer（髪・服など）の Bounds の判定がずれて、メッシュが丸ごと描かれなくなるため
        [SerializeField] float cullingAreaMultiplier = 3f;

        //アプリの walkBlockFrame（エミュレーターでは移動が妨げられないので使わない）
        const float OpaqueAlpha = 0.1f;
        //キャラクターのウィンドウの描画の解像度の上限（幅・高さの大きい方のピクセル）
        const float MaxRenderSize = 4096f;

        Transform _model;
        Animator _animator;
        EmulatorDesktop _desktop;
        EmulatorAnimatorSync _sync;
        Camera _camera;
        RenderTexture _renderTexture;
        Texture2D _pixelReader;
        CharacterWindowElement _windowElement;
        Label _status;
        EmulatorDebugMenu _debugMenu;
        EmulatorConversation _conversation;
        //吹き出しを置く層。アプリの Canvas と同じ大きさ（起動時のウィンドウの大きさのピクセル）で置き、ウィンドウの大きさに引き伸ばす。
        //描画の解像度はウィンドウの大きさに合わせて変わるので、描画のピクセルで置くと文字や余白の大きさが拡大率で変わってしまう
        VisualElement _bubbleLayer;
        bool _isSpeaking;
        bool _isThinking;
        int _agentActivity;

        Vector3 _modelBasePosition;
        float _frontYaw;
        float _scale;

        //キャラクターのウィンドウの中心（足元）。疑似デスクトップのピクセル（下が正）
        Vector2 _feet;

        bool _isTimerActive;
        bool _isWalkRequested;
        float _currentActionLimit;
        EmulatorGroundAction _currentAction = EmulatorGroundAction.Idle;
        bool _isWaitingStateEnter;
        float _stateEnterWaitElapsed;
        int _waitStateHash;
        float _waitStateElapsed;
        bool _needsLanding;
        bool _wasAirborne;
        bool _isDragging;
        bool _isFalling;
        bool _isOnWindow;
        bool _isGrounded;
        bool _gravityPaused;
        float _fallSpeed;
        EmulatorSurface _surface = EmulatorSurface.None;
        EmulatorDesktop.PseudoWindow _followWindow;
        float _followOffsetX;

        bool _isWalkActive;
        bool _isFrontFacingAfterWalkPending;
        float _walkCurrentX;
        float _walkTargetX;
        int _lastFacingDir;

        float _sitYOffset;
        bool _sitOffsetActive;
        float _currentYOffset;
        float _yOffsetFrom;
        float _yOffsetTarget;
        float _yOffsetBlendElapsed;

        public bool IsDragging => _isDragging;
        public bool IsFalling => _isFalling;
        public bool IsOnWindow => _isOnWindow;
        public bool IsSpeaking => _isSpeaking;
        public bool IsThinking => _isThinking;
        public int AgentActivity => _agentActivity;
        public EmulatorGroundAction CurrentAction => _currentAction;
        /// <summary>設定のコンポーネントから作ったキャラクターのデータ（エクスポートの companion_data と同じ作り方。<see cref="CompanionAuthoring.WriteAll"/>）</summary>
        public CompanionCharacterData CharacterData { get; set; }

        /// <summary>揺れモノ（アプリと同じ計算。揺れモノがなければ null）</summary>
        CompanionSpringBoneRunner _springRunner;

        /// <summary>表情とリップシンク（アプリと同じ計算。設定がなければ null）</summary>
        CompanionFaceRunner _faceRunner;

        /// <summary>表情とリップシンクの設定があるか</summary>
        public bool HasFace => _faceRunner != null;

        /// <summary>クリックの当たり判定からエフェクトを除く（アプリと同じ）。初めて判定するときに作る</summary>
        CompanionEffectHitTest _effectHitTest;
        public float Scale => _scale;
        public Vector2 Feet => _feet;
        /// <summary>キャラクターのウィンドウの起動時の大きさ（拡大率の基準。描画の解像度）</summary>
        Vector2 StartupWindowSize => EmulatorRules.StartupWindowSize(baseWindowSize, _desktop.Resolution);

        /// <summary>キャラクターのウィンドウの大きさ（画面より大きくなることもある。アプリと同じ）</summary>
        Vector2 WindowSize => EmulatorRules.CharacterWindowSize(StartupWindowSize, _scale) * windowSizeRatio;

        public Rect WindowRect
        {
            get
            {
                var size = WindowSize;
                return new Rect(_feet - size * 0.5f, size);
            }
        }

        /// <summary>
        /// キャラクターを受け取って始める。controller が null なら、アニメーターにもとから設定されたものを使う
        /// </summary>
        public void Setup(Transform model, Animator animator, EmulatorDesktop desktop, RuntimeAnimatorController controller, CompanionActionSettings actions)
        {
            _model = model;
            _animator = animator;
            _desktop = desktop;

            if (_animator != null)
            {
                if (controller != null) _animator.runtimeAnimatorController = controller;
                _animator.applyRootMotion = false;
                _animator.Rebind();
                _sync = new EmulatorAnimatorSync(_animator);
            }

            ApplyActionSettings(actions);
            SetupCameraAndWindow();

            _scale = Mathf.Clamp(initialScale, minScale, maxScale);
            _model.localScale = Vector3.one * _scale;
            ResizeWindow();

            //アプリは起動したウィンドウの位置から落ちて着地する。エミュレーターは画面の上のほうから始める
            _feet = new Vector2(_desktop.ScreenSize.x * 0.5f, _desktop.ScreenSize.y * 0.25f);

            SetupSpringBones();
            SetupFace();

            InitializeStartupState();
            CharacterAnimationHosts.Register(this);
        }

        void OnDestroy()
        {
            CharacterAnimationHosts.Unregister(this);
            if (_renderTexture != null)
            {
                _renderTexture.Release();
                Destroy(_renderTexture);
            }
            if (_pixelReader != null) Destroy(_pixelReader);
            _effectHitTest?.Dispose();
            _windowElement?.RemoveFromHierarchy();
        }

        void ApplyActionSettings(CompanionActionSettings settings)
        {
            //アプリの CompanionCharacter.ApplyActionSettings と同じ
            if (settings == null || !settings.enabled) return;

            idleAction = ToActionRange(settings.idle, idleAction);
            sitAction = ToActionRange(settings.sit, sitAction);
            walkAction = ToActionRange(settings.walk, walkAction);
        }

        static ActionRange ToActionRange(CompanionActionSettings.ActionRange range, ActionRange fallback)
        {
            if (range == null) return fallback;

            float min = Mathf.Max(0f, Mathf.Min(range.min, range.max));
            float max = Mathf.Max(0f, Mathf.Max(range.min, range.max));
            return new ActionRange(Mathf.Max(0f, range.weight), min, max);
        }

        void SetupCameraAndWindow()
        {
            //アプリのキャラクターのカメラ（Character.unity）: 正投影、大きさ 4、ワールドの (0, 0, 10) に固定して -Z を見る。
            //キャラクターはプレハブに保存された位置（シーンで置いた位置）に出るので、原点から離して置くとウィンドウの中心（足元）からずれる。アプリと同じにする
            _modelBasePosition = _model.position;
            var cameraObject = new GameObject("EmulatorCharacterCamera") { hideFlags = HideFlags.DontSave };
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = new Vector3(0f, 0f, cameraDistance);
            cameraObject.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            _camera = cameraObject.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = orthographicSize * windowSizeRatio;
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 100f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.allowHDR = false;
            _camera.allowMSAA = false;

            //アプリと同じく、カメラの方を向かせる（アプリは向く先の高さを 0 にしている）
            var look = _camera.transform.position;
            look.y = 0f;
            _model.LookAt(look, Vector3.up);
            _frontYaw = _model.rotation.eulerAngles.y;

            _pixelReader = new Texture2D(1, 1, TextureFormat.RGBA32, false);

            _windowElement = new CharacterWindowElement(IsOpaqueAt);
            _windowElement.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _windowElement.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _windowElement.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _windowElement.RegisterCallback<WheelEvent>(OnWheel);
            _desktop.CharacterLayer.Add(_windowElement);

            _status = new Label { pickingMode = PickingMode.Ignore };
            _status.style.position = Position.Absolute;
            _status.style.left = 12;
            _status.style.top = 10;
            _status.style.color = Color.white;
            _status.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            _status.style.paddingLeft = 8;
            _status.style.paddingRight = 8;
            _status.style.paddingTop = 4;
            _status.style.paddingBottom = 4;
            _desktop.OverlayLayer.Add(_status);

            _bubbleLayer = new VisualElement { name = "bubbles", pickingMode = PickingMode.Ignore };
            _bubbleLayer.style.position = Position.Absolute;
            _bubbleLayer.style.left = 0;
            _bubbleLayer.style.top = 0;
            _bubbleLayer.style.transformOrigin = new TransformOrigin(0, 0);
            _windowElement.Add(_bubbleLayer);
            //吹き出しはキャラクターのウィンドウの外には出ない（アプリと同じ）
            _windowElement.style.overflow = Overflow.Hidden;
            _conversation = new EmulatorConversation(_desktop, this, _bubbleLayer);

            //メニューはキャラクターより手前に出すので、デスクトップの最後に置く
            _debugMenu = new EmulatorDebugMenu(_desktop.Root, this);
        }

        void ResizeWindow()
        {
            //アプリは起動時の解像度のまま描いてウィンドウに引き伸ばすが、エミュレーターでは粗くならないよう、今のウィンドウの大きさで描く。
            //カメラに写る範囲もウィンドウと同じ比で広げ、キャラクターとウィンドウの枠が同じ比で大きさを変えるようにする（2026-12-16、ユーザーの指定）
            var size = WindowSize;
            float startupHeight = Mathf.Max(1f, StartupWindowSize.y * windowSizeRatio);
            _camera.orthographicSize = orthographicSize * windowSizeRatio * (size.y / startupHeight);

            //大きくしすぎたときは、縦横比を保ったまま描画の解像度だけ抑える
            float limit = Mathf.Min(1f, MaxRenderSize / Mathf.Max(size.x, size.y));
            int width = Mathf.Max(16, Mathf.RoundToInt(size.x * limit));
            int height = Mathf.Max(16, Mathf.RoundToInt(size.y * limit));

            if (_renderTexture == null || _renderTexture.width != width || _renderTexture.height != height)
            {
                if (_renderTexture != null)
                {
                    _camera.targetTexture = null;
                    _renderTexture.Release();
                    Destroy(_renderTexture);
                }

                //Game ビューでは縮めて表示するので、ミップマップを作って滑らかに縮める（作らないと輪郭がギザギザになる）
                _renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                {
                    name = "EmulatorCharacterWindow",
                    useMipMap = true,
                    autoGenerateMips = true,
                    filterMode = FilterMode.Trilinear,
                };
                _renderTexture.Create();
                _camera.targetTexture = _renderTexture;
                _windowElement.style.backgroundImage = Background.FromRenderTexture(_renderTexture);
            }
            ExpandCullingArea();
        }

        /// <summary>
        /// カリングの判定を、写る範囲より広くする（描く範囲は変えない）。写る範囲は拡大率で変わるので、ウィンドウの大きさを変えるたびに設定する
        /// </summary>
        void ExpandCullingArea()
        {
            _camera.ResetCullingMatrix();
            var projection = _camera.projectionMatrix;
            float shrink = 1f / Mathf.Max(1f, cullingAreaMultiplier);
            projection.m00 *= shrink;
            projection.m11 *= shrink;
            _camera.cullingMatrix = projection * _camera.worldToCameraMatrix;
        }

        void InitializeStartupState()
        {
            //アプリの InitializeCharacterStartupState と同じ
            if (_sync != null)
            {
                _sync.SetFalling(false);
                _sync.SetGrabbed(false);
                _sync.SetIsOnWindow(false);
                _sync.SetGroundAction(_currentAction);
                _sync.SetFacing(0);
                _sync.SetSpeaking(false);
                _sync.SetThinking(false);
                _sync.SetAgentActivity(0);
                _sync.FireTrigger(CompanionAnimatorParameters.OnSpawned);
            }

            _needsLanding = true;
            _wasAirborne = false;
        }

        void Update()
        {
            if (_model == null || _desktop == null) return;

            _sync?.UpdateTriggers();
            StateEnterWaitUpdate();
            ActionDecisionUpdate();
            ApplyCharacterYOffset();
            WalkUpdate();
            FrontFacingAfterWalkUpdate();
            FallingUpdate();
            LandingUpdate();
            _conversation?.Update();
            UpdateWindowElement();
        }

        // ---- 行動（アプリの ActionDecisionUpdate・ChangeGroundAction・StateEnterWaitUpdate・BeginCurrentAction）

        void ActionDecisionUpdate()
        {
            if (_needsLanding || _isFalling || _isDragging || _isOnWindow || !_isTimerActive || _currentAction == EmulatorGroundAction.Walk) return;

            _currentActionLimit -= Time.deltaTime;
            if (_currentActionLimit > 0f) return;

            ChangeGroundAction(PickNextAction());
        }

        /// <summary>地面の行動を変える（デバッグの操作からも使う）</summary>
        public void ChangeGroundAction(EmulatorGroundAction action)
        {
            _currentAction = action;
            _sync?.SetGroundAction(action);

            _isTimerActive = false;
            _currentActionLimit = 0f;
            _isWalkRequested = false;
            _isWaitingStateEnter = true;
            _stateEnterWaitElapsed = 0f;
            _waitStateHash = 0;
            _waitStateElapsed = 0f;
        }

        void StateEnterWaitUpdate()
        {
            if (!_isWaitingStateEnter) return;

            if (_animator == null || _animator.runtimeAnimatorController == null || !_animator.isActiveAndEnabled)
            {
                BeginCurrentAction();
                return;
            }

            _stateEnterWaitElapsed += Time.deltaTime;
            if (_stateEnterWaitElapsed >= stateEnterMaxWaitSeconds)
            {
                BeginCurrentAction();
                return;
            }

            var state = _animator.IsInTransition(0) ? _animator.GetNextAnimatorStateInfo(0) : _animator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != _waitStateHash)
            {
                _waitStateHash = state.fullPathHash;
                _waitStateElapsed = 0f;
                return;
            }

            _waitStateElapsed += Time.deltaTime;
            if (_waitStateElapsed < stuckStateLoops * Mathf.Max(state.length, 0.5f)) return;

            Debug.Log($"[CompanionEmulator] The animator stays in a state that is not {_currentAction}. Starting the action without a state signal.");
            BeginCurrentAction();
        }

        void BeginCurrentAction()
        {
            _isWaitingStateEnter = false;

            if (_isOnWindow) return;

            if (_currentAction == EmulatorGroundAction.Walk)
            {
                _isWalkRequested = true;
                return;
            }

            _isTimerActive = true;
            _currentActionLimit = PickActionDuration(_currentAction);
        }

        public void OnAnimatorStateEntered(CompanionAnimatorState state)
        {
            if (!_isWaitingStateEnter || _isDragging || _isFalling || _needsLanding) return;
            if (!IsStateOf(_currentAction, state)) return;

            BeginCurrentAction();
        }

        static bool IsStateOf(EmulatorGroundAction action, CompanionAnimatorState state)
        {
            switch (action)
            {
                case EmulatorGroundAction.Idle: return state == CompanionAnimatorState.Idle;
                case EmulatorGroundAction.Walk: return state == CompanionAnimatorState.Walk;
                case EmulatorGroundAction.Sit: return state == CompanionAnimatorState.Sit || state == CompanionAnimatorState.WindowSit;
                default: return false;
            }
        }

        void LandingUpdate()
        {
            if (!_needsLanding || _isDragging || _isFalling || !_isGrounded) return;

            _needsLanding = false;
            if (_wasAirborne)
            {
                _wasAirborne = false;
                _sync?.FireTrigger(CompanionAnimatorParameters.OnLanded);
            }

            ChangeGroundAction(_isOnWindow ? EmulatorGroundAction.Sit : EmulatorGroundAction.Idle);
        }

        EmulatorGroundAction PickNextAction()
        {
            return EmulatorRules.PickNextAction(_currentAction, _isOnWindow, idleAction.weight, walkAction.weight, sitAction.weight,
                UnityEngine.Random.value * 0.99999f);
        }

        float PickActionDuration(EmulatorGroundAction action)
        {
            switch (action)
            {
                case EmulatorGroundAction.Sit: return UnityEngine.Random.Range(sitAction.minRange, sitAction.maxRange);
                case EmulatorGroundAction.Idle: return UnityEngine.Random.Range(idleAction.minRange, idleAction.maxRange);
                default: return 0f;
            }
        }

        // ---- 歩き（アプリの WalkUpdate・PickWalkTargetX・ApplyFacing・CompleteWalk・FrontFacingAfterWalkUpdate）

        void WalkUpdate()
        {
            if (_currentAction != EmulatorGroundAction.Walk || _isWaitingStateEnter) return;

            if (_isDragging)
            {
                if (_isWalkActive) ApplyFrontFacing();
                _isWalkActive = false;
                _lastFacingDir = 0;
                return;
            }

            if (!_isWalkActive)
            {
                if (!_isWalkRequested) return;
                _isWalkRequested = false;

                float minX = walkPadding;
                float maxX = Mathf.Max(minX, _desktop.ScreenSize.x - walkPadding);
                float currentX = _feet.x;
                float distance = UnityEngine.Random.Range(walkAction.minRange, walkAction.maxRange);
                int direction = UnityEngine.Random.value < 0.5f ? -1 : 1;
                _walkTargetX = EmulatorRules.PickWalkTargetX(currentX, minX, maxX, distance, direction, walkAction.minRange);
                _walkCurrentX = currentX;
                _isWalkActive = true;
            }

            float nextX = Mathf.MoveTowards(_walkCurrentX, _walkTargetX, walkSpeed * Mathf.Abs(_scale) * Time.deltaTime);
            float deltaX = nextX - _walkCurrentX;

            ApplyFacing(deltaX);
            MoveWindow(deltaX, 0f);
            _walkCurrentX = nextX;

            if (Mathf.Abs(_walkTargetX - _walkCurrentX) <= Mathf.Max(0.1f, walkReachThreshold))
            {
                CompleteWalk();
            }
        }

        void ApplyFrontFacing()
        {
            var euler = _model.rotation.eulerAngles;
            _model.rotation = Quaternion.Euler(euler.x, _frontYaw, euler.z);
            _lastFacingDir = 0;
            _sync?.SetFacing(0);
        }

        void ApplyFacing(float deltaX)
        {
            if (Mathf.Abs(deltaX) <= Mathf.Epsilon) return;

            int directionSign = deltaX > 0f ? 1 : -1;
            if (_lastFacingDir == directionSign) return;

            _lastFacingDir = directionSign;
            var euler = _model.rotation.eulerAngles;
            //アプリと同じ。カメラは -Z を向くので、画面の右はワールドの -X
            _model.rotation = Quaternion.Euler(euler.x, directionSign > 0 ? -90f : 90f, euler.z);
            _sync?.SetFacing(directionSign);
        }

        void CompleteWalk()
        {
            _isWalkActive = false;
            _isFrontFacingAfterWalkPending = true;

            if (_currentAction != EmulatorGroundAction.Walk || _needsLanding || _isFalling) return;

            ChangeGroundAction(PickNextAction());
        }

        void FrontFacingAfterWalkUpdate()
        {
            if (!_isFrontFacingAfterWalkPending) return;

            if (_isWalkActive)
            {
                _isFrontFacingAfterWalkPending = false;
                return;
            }

            if (_sync != null && _sync.IsPlayingStateWithTag(CompanionAnimatorParameters.WalkStateTag)) return;

            _isFrontFacingAfterWalkPending = false;
            ApplyFrontFacing();
        }

        // ---- 落下と着地（アプリの FallingUpdate・FollowSupportWindow・CommitGroundedTransition など）

        void FallingUpdate()
        {
            if (_isDragging)
            {
                if (!_gravityPaused)
                {
                    _isGrounded = false;
                    _surface = EmulatorSurface.None;
                    _followWindow = null;
                    _gravityPaused = true;
                    _fallSpeed = 0f;
                    SyncOnWindowState(false);
                    SetFallingState(false);
                }
                return;
            }

            _gravityPaused = false;

            FollowSupportWindow();

            var windows = _desktop.VisibleWindowRects;
            EmulatorSupport support;
            int followIndex = _followWindow != null ? IndexOfVisible(_followWindow) : -1;
            if (followIndex >= 0)
            {
                support = new EmulatorSupport
                {
                    Distance = windows[followIndex].yMin - _feet.y, Surface = EmulatorSurface.WindowTop, WindowIndex = followIndex,
                };
                CommitGrounded(support.Distance, support);
                return;
            }

            support = EmulatorRules.FindSupport(_feet, windows, _desktop.GroundY, groundedPixels);

            if (support.Distance <= groundedPixels)
            {
                CommitGrounded(support.Distance, support);
                return;
            }

            _fallSpeed = EmulatorRules.NextFallSpeed(_fallSpeed, gravity, maxFallSpeed, Time.deltaTime);
            float move = Mathf.Clamp(_fallSpeed * Time.deltaTime, 0f, support.Distance);
            if (move > 0f) MoveWindow(0f, move);

            if (move >= support.Distance - groundedPixels)
            {
                CommitGrounded(0f, support);
            }
            else
            {
                CommitAirTransition();
            }
        }

        void FollowSupportWindow()
        {
            if (!_isGrounded || _surface != EmulatorSurface.WindowTop || _followWindow == null) return;

            int index = IndexOfVisible(_followWindow);
            //最小化・閉じた、手前のウィンドウに上端が隠れた、端から足元が出たら離れる（アプリの DetachWindowTop）
            if (index < 0 || EmulatorRules.IsTopEdgeHidden(_desktop.VisibleWindowRects, index, _feet.x))
            {
                DetachWindowTop();
                return;
            }

            var rect = _followWindow.Rect;
            if (_feet.x < rect.xMin || _feet.x > rect.xMax)
            {
                DetachWindowTop();
                return;
            }

            float deltaX = rect.xMin + _followOffsetX - _feet.x;
            float deltaY = rect.yMin - _feet.y;
            if (Mathf.Abs(deltaX) > 0.001f || Mathf.Abs(deltaY) > 0.001f) MoveWindow(deltaX, deltaY);
        }

        int IndexOfVisible(EmulatorDesktop.PseudoWindow window)
        {
            int count = _desktop.VisibleWindowRects.Count;
            for (int i = 0; i < count; i++)
            {
                if (_desktop.VisibleWindowAt(i) == window) return i;
            }
            return -1;
        }

        void DetachWindowTop()
        {
            _followWindow = null;
            _isGrounded = false;
            _surface = EmulatorSurface.None;
            SyncOnWindowState(false);
            SetFallingState(true);
        }

        void CommitGrounded(float deltaY, EmulatorSupport support)
        {
            if (Mathf.Abs(deltaY) > 0.001f) MoveWindow(0f, deltaY);

            SetDraggingState(false);
            _fallSpeed = 0f;
            _isGrounded = true;
            _surface = support.Surface;

            if (support.Surface == EmulatorSurface.WindowTop && support.WindowIndex >= 0)
            {
                var window = _desktop.VisibleWindowAt(support.WindowIndex);
                if (window != _followWindow)
                {
                    _followWindow = window;
                    _followOffsetX = _feet.x - window.Rect.xMin;
                }
            }
            else
            {
                _followWindow = null;
            }

            SyncOnWindowState(support.Surface == EmulatorSurface.WindowTop);
            SetFallingState(false);
        }

        void CommitAirTransition()
        {
            _isGrounded = false;
            _surface = EmulatorSurface.None;
            _followWindow = null;
            SyncOnWindowState(false);
            SetFallingState(true);
        }

        /// <summary>キャラクターのウィンドウを動かす（下が正）。下へ動いたら落下中とする（アプリの UpdateFallingStateFromWindowMove）</summary>
        void MoveWindow(float deltaX, float deltaY)
        {
            _feet += new Vector2(deltaX, deltaY);
            _springRunner?.AddWindowMovement(WindowMovementToWorld(deltaX, deltaY));
            if (!_isDragging) SetFallingState(deltaY > 0.001f);
        }

        /// <summary>揺れモノを組み立てる（アプリの CompanionCharacter と同じく、置いて向きと拡大率を決めたあと）</summary>
        void SetupSpringBones()
        {
            var springBone = CharacterData?.springBone;
            if (springBone == null || springBone.springs == null || springBone.springs.Count == 0) return;

            var warnings = new System.Collections.Generic.List<string>();
            _springRunner = _model.gameObject.AddComponent<CompanionSpringBoneRunner>();
            _springRunner.Initialize(springBone, warnings);
            foreach (var warning in warnings) Debug.LogWarning($"[CompanionEmulator] spring bone: {warning}");
        }

        /// <summary>表情とリップシンクを組み立てる（アプリの CompanionCharacter と同じ）</summary>
        void SetupFace()
        {
            var face = CharacterData?.face;
            if (face == null || (!face.HasExpressions && !face.HasLipSync)) return;

            var warnings = new System.Collections.Generic.List<string>();
            _faceRunner = _model.gameObject.AddComponent<CompanionFaceRunner>();
            _faceRunner.Initialize(face, _animator, warnings);
            foreach (var warning in warnings) Debug.LogWarning($"[CompanionEmulator] face: {warning}");
        }

        /// <summary>表情を感情の強さにする（null なら neutral に戻す）</summary>
        public void SetEmotion(CompanionEmotionScores scores) => _faceRunner?.SetEmotion(scores);

        /// <summary>口の形を、声の大きさ（0〜1）と 1 つの母音にする。母音が null なら口を閉じる</summary>
        public void SetMouth(float volume, string phoneme)
        {
            if (_faceRunner == null) return;
            if (phoneme == null)
            {
                _faceRunner.StopLipSync();
                return;
            }
            _faceRunner.SetLipSync(volume, new[] { new System.Collections.Generic.KeyValuePair<string, float>(phoneme, 1f) });
        }

        /// <summary>ウィンドウの移動（画面のピクセル。下が正）を、キャラクターが動いたのと同じワールドの移動にする</summary>
        Vector3 WindowMovementToWorld(float deltaX, float deltaY)
        {
            if (_camera == null) return Vector3.zero;
            float windowHeight = WindowSize.y;
            if (windowHeight <= 0f) return Vector3.zero;

            float unitsPerPixel = 2f * _camera.orthographicSize / windowHeight;
            return (_camera.transform.right * deltaX - _camera.transform.up * deltaY) * unitsPerPixel;
        }

        void SyncOnWindowState(bool onWindow)
        {
            bool applied = onWindow && !_isDragging;
            if (_isOnWindow == applied) return;

            _isOnWindow = applied;
            _sync?.SetIsOnWindow(applied);
            if (!applied) _needsLanding = true;
        }

        void SetDraggingState(bool dragging)
        {
            if (_isDragging == dragging) return;

            _isDragging = dragging;
            _sync?.SetGrabbed(dragging);

            if (dragging)
            {
                StopGroundActionForAirborne();
                ResetSitYOffset();
            }
        }

        void SetFallingState(bool falling)
        {
            if (_isFalling == falling) return;

            _isFalling = falling;
            _sync?.SetFalling(falling);
            if (falling) StopGroundActionForAirborne();
        }

        void StopGroundActionForAirborne()
        {
            _isTimerActive = false;
            _currentActionLimit = 0f;
            _isWalkRequested = false;
            _isWaitingStateEnter = false;
            _needsLanding = true;
            _wasAirborne = true;
        }

        // ---- 座りの Y オフセット（アプリの SetSitYOffset・ResetSitYOffset・ApplyCharacterYOffset）

        public bool OwnsAnimator(Animator animator) => animator != null && animator == _animator;

        public void SetSitYOffset(float yOffset)
        {
            _sitYOffset = yOffset;
            _sitOffsetActive = true;
        }

        public void ResetSitYOffset()
        {
            _sitYOffset = 0f;
            _sitOffsetActive = false;
        }

        void ApplyCharacterYOffset()
        {
            float target = _sitOffsetActive ? _sitYOffset : 0f;
            if (!Mathf.Approximately(target, _yOffsetTarget))
            {
                _yOffsetFrom = _currentYOffset;
                _yOffsetTarget = target;
                _yOffsetBlendElapsed = 0f;
            }

            _yOffsetBlendElapsed += Time.deltaTime;
            float blend = yOffsetBlendSeconds > 0f ? Mathf.Clamp01(_yOffsetBlendElapsed / yOffsetBlendSeconds) : 1f;
            _currentYOffset = Mathf.Lerp(_yOffsetFrom, _yOffsetTarget, blend);

            var position = _model.position;
            position.y = _modelBasePosition.y + _currentYOffset * Mathf.Abs(_model.localScale.y);
            _model.position = position;
        }

        // ---- 表示と操作（ドラッグ・クリック・ホイール）

        void UpdateWindowElement()
        {
            var rect = WindowRect;
            _windowElement.style.left = rect.x;
            _windowElement.style.top = rect.y;
            _windowElement.style.width = rect.width;
            _windowElement.style.height = rect.height;
            _windowElement.ShowFrame(EmulatorPrefs.ShowCharacterWindow);

            var canvas = CanvasSize;
            _bubbleLayer.style.width = canvas.x;
            _bubbleLayer.style.height = canvas.y;
            _bubbleLayer.style.scale = new Scale(new Vector3(rect.width / Mathf.Max(1f, canvas.x), rect.height / Mathf.Max(1f, canvas.y), 1f));

            string surface = _isDragging ? "掴まれ" : _isFalling ? "落下" : _isOnWindow ? "ウィンドウの上" : _surface == EmulatorSurface.Taskbar ? "タスクバーの上" : "-";
            _status.text = $"行動: {_currentAction}　場所: {surface}　拡大率: {_scale:0.0}\n" +
                           "キャラクターの上で: ドラッグで掴む・クリック・ホイールで拡縮・右クリックでデバッグ用のメニュー";
        }

        bool _pressed;
        bool _dragStarted;
        Vector2 _pressPosition;
        Vector2 _lastPointer;

        void OnPointerDown(PointerDownEvent e)
        {
            //右クリックはデバッグ用のメニュー（アプリでは設定ダイアログ）
            if (e.button == 1)
            {
                _debugMenu.Open(e.position);
                e.StopPropagation();
                return;
            }

            if (e.button != 0) return;

            _pressed = true;
            _dragStarted = false;
            _pressPosition = e.position;
            _lastPointer = e.position;
            _windowElement.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent e)
        {
            if (!_pressed || !_windowElement.HasPointerCapture(e.pointerId)) return;

            Vector2 position = e.position;
            if (!_dragStarted && Vector2.Distance(position, _pressPosition) > dragThreshold)
            {
                _dragStarted = true;
                SetDraggingState(true);
            }

            if (_dragStarted)
            {
                _feet += position - _lastPointer;
            }
            _lastPointer = position;
        }

        void OnPointerUp(PointerUpEvent e)
        {
            if (!_pressed || e.button != 0) return;

            _pressed = false;
            _windowElement.ReleasePointer(e.pointerId);

            if (_dragStarted)
            {
                //離したら重力が戻って落ちる（アプリと同じく、ドラッグの終わりは次の落下の更新で確定する）
                SetDraggingState(false);
            }
            else
            {
                _sync?.FireTrigger(CompanionAnimatorParameters.OnClicked);
            }
            _dragStarted = false;
        }

        void OnWheel(WheelEvent e)
        {
            if (_isDragging || Mathf.Approximately(e.delta.y, 0f)) return;

            //アプリは 1 ノッチ（120）ごとに scrollStep だけ変える。UI Toolkit のホイールの量は環境で違うので、1 回を 1 ノッチとする
            float notch = -Mathf.Sign(e.delta.y) * scrollMultiplier;
            SetScale(_scale + notch * scrollStep);
            e.StopPropagation();
        }

        // ---- デバッグ用のメニューからの操作（アプリでは、TTS・エージェント・メインプロセスから来るもの）

        /// <summary>拡大率を変える（アプリの SetCharacterScale。範囲に収める）</summary>
        public void SetScale(float scale)
        {
            _scale = Mathf.Clamp(scale, Mathf.Min(minScale, maxScale), Mathf.Max(minScale, maxScale));
            _model.localScale = Vector3.one * _scale;
            ResizeWindow();
        }

        public void FireTrigger(string name) => _sync?.FireTrigger(name);

        /// <summary>キャラクターのウィンドウの描画の大きさ（ピクセル。アプリの Screen.width・height）</summary>
        internal Vector2 RenderSize => _renderTexture != null ? new Vector2(_renderTexture.width, _renderTexture.height) : Vector2.one;

        /// <summary>
        /// アプリの Canvas の大きさ（ピクセル。アプリの Screen.width・height = 起動時のウィンドウの大きさ）。吹き出しはこの座標で置く。
        /// 描画のピクセルにこの比（<see cref="CanvasPerRenderPixel"/>）を掛けると Canvas のピクセルになる
        /// </summary>
        internal Vector2 CanvasSize => StartupWindowSize;

        internal float CanvasPerRenderPixel => RenderSize.x > 0f ? CanvasSize.x / RenderSize.x : 1f;

        /// <summary>キャラクターに吹き出しの基準点の設定（SpeechBubbleAnchor）があるか</summary>
        internal bool HasBubbleAnchor => CharacterData?.speechBubbleAnchor != null && CharacterData.speechBubbleAnchor.enabled;

        /// <summary>
        /// その側の吹き出しの基準点（しっぽの先）の、描画のピクセル（下が 0）。その側の基準点がなければ false
        /// （アプリの CharacterSpeechBubbleUI.TryGetBubbleTipScreenPoint）
        /// </summary>
        internal bool TryGetBubbleTip(Antem0613.MatieCoreSDK.CompanionBubbleSide side, out Vector2 tip)
        {
            tip = default;
            var anchor = CharacterData?.speechBubbleAnchor;
            if (_camera == null || _model == null || anchor == null) return false;
            if (!anchor.TryGetSideWorldPosition(_model, side, out var world)) return false;

            var screen = _camera.WorldToScreenPoint(world);
            if (screen.z <= 0f) return false;
            tip = screen;
            return true;
        }

        /// <summary>
        /// 吹き出しの基準の位置（アプリの CharacterSpeechBubbleUI.TryGetCharacterAnchorWorldPosition）。
        /// 基準点の設定（SpeechBubbleAnchor）があればそれ、なければ Humanoid の Head ボーン → 名前で探す → ルートの最初の子
        /// </summary>
        Vector3 GetBubbleAnchorWorldPosition()
        {
            var anchor = CharacterData?.speechBubbleAnchor;
            if (anchor != null && anchor.enabled) return anchor.GetWorldPosition(_model);

            Transform headBone = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (headBone == null) headBone = FindChild(_model, "Head");
            if (headBone == null) headBone = _model.childCount > 0 ? _model.GetChild(0) : _model;
            return headBone.position;
        }

        /// <summary>
        /// キャラクターの描かれた範囲と、頭の位置（描画のピクセル。下が 0）。アプリの CharacterSpeechBubbleUI.TryGetCharacterScreenRect と同じ計算
        /// </summary>
        internal bool TryGetCharacterScreenRect(out Rect screenRect, out Vector2 head)
        {
            screenRect = default;
            head = default;
            if (_camera == null || _model == null) return false;

            bool hasBounds = false;
            Bounds bounds = default;
            foreach (var renderer in _model.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                if (!hasBounds) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                hasBounds = true;
            }
            if (!hasBounds) return false;

            var headScreen = _camera.WorldToScreenPoint(GetBubbleAnchorWorldPosition());
            if (headScreen.z <= 0f) return false;
            head = headScreen;

            var size = RenderSize;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            bool hasPoint = false;
            for (int i = 0; i < 8; i++)
            {
                var corner = bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var point = _camera.WorldToScreenPoint(corner);
                if (point.z <= 0f) continue;
                hasPoint = true;
                minX = Mathf.Min(minX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxX = Mathf.Max(maxX, point.x);
                maxY = Mathf.Max(maxY, point.y);
            }
            if (!hasPoint) return false;

            minX = Mathf.Clamp(minX, 0f, size.x);
            maxX = Mathf.Clamp(maxX, 0f, size.x);
            minY = Mathf.Clamp(minY, 0f, size.y);
            maxY = Mathf.Clamp(maxY, 0f, size.y);
            if (maxX <= minX || maxY <= minY) return false;

            screenRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
            return true;
        }

        static Transform FindChild(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindChild(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>話している（アプリでは音声の再生中）</summary>
        public void SetSpeaking(bool speaking)
        {
            _isSpeaking = speaking;
            _sync?.SetSpeaking(speaking);
        }

        /// <summary>返事を考えている（アプリでは応答を待つ間）</summary>
        public void SetThinking(bool thinking)
        {
            _isThinking = thinking;
            _sync?.SetThinking(thinking);
        }

        /// <summary>エージェントの作業内容（0 は作業なし）</summary>
        public void SetAgentActivity(int activity)
        {
            _agentActivity = activity;
            _sync?.SetAgentActivity(activity);
        }

        /// <summary>
        /// キャラクターのウィンドウの中の点が、描かれた不透明な画素か（アプリと同じく、不透明な画素だけを当たりにする）
        /// </summary>
        bool IsOpaqueAt(Vector2 localPoint, Vector2 elementSize)
        {
            if (_renderTexture == null || elementSize.x <= 0f || elementSize.y <= 0f) return false;

            int x = Mathf.Clamp(Mathf.FloorToInt(localPoint.x / elementSize.x * _renderTexture.width), 0, _renderTexture.width - 1);
            //要素は上が 0、テクスチャの読み出しは下が 0
            int y = Mathf.Clamp(Mathf.FloorToInt((1f - localPoint.y / elementSize.y) * _renderTexture.height), 0, _renderTexture.height - 1);

            var previous = RenderTexture.active;
            RenderTexture.active = _renderTexture;
            _pixelReader.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
            RenderTexture.active = previous;
            if (_pixelReader.GetPixel(0, 0).a <= OpaqueAlpha) return false;

            //エフェクトの部分はクリックを通す（spec/sdk.md §2.7）。エフェクトが見えているときだけ、その画素をエフェクトなしで描き直す
            if (_effectHitTest == null)
            {
                _effectHitTest = new CompanionEffectHitTest();
                _effectHitTest.CollectFrom(_animator);
            }
            if (_effectHitTest.RendererCount == 0 || !_effectHitTest.HasVisibleEffects) return true;

            return !_effectHitTest.TryReadAlphaWithoutEffects(_camera, x, y, _renderTexture.width, _renderTexture.height, out float alpha)
                || alpha > OpaqueAlpha;
        }

        /// <summary>
        /// キャラクターのウィンドウの表示。描かれた画素の上だけを当たりにする（透明なところは下のウィンドウを操作できる）
        /// </summary>
        sealed class CharacterWindowElement : VisualElement
        {
            readonly Func<Vector2, Vector2, bool> _isOpaque;
            readonly Label _caption;
            //同じ点の判定を 1 フレームに何度も読まない
            int _cachedFrame = -1;
            Vector2 _cachedPoint;
            bool _cachedResult;

            public CharacterWindowElement(Func<Vector2, Vector2, bool> isOpaque)
            {
                _isOpaque = isOpaque;
                name = "character-window";
                style.position = Position.Absolute;
                style.unityBackgroundScaleMode = ScaleMode.StretchToFill;

                _caption = new Label("キャラクターのウィンドウ") { pickingMode = PickingMode.Ignore };
                _caption.style.position = Position.Absolute;
                _caption.style.left = 4;
                _caption.style.top = 2;
                _caption.style.fontSize = 11;
                _caption.style.color = new Color(1f, 1f, 1f, 0.7f);
                Add(_caption);
            }

            public void ShowFrame(bool show)
            {
                var color = show ? new Color(1f, 0.85f, 0.3f, 0.6f) : new Color(0f, 0f, 0f, 0f);
                EmulatorStyles.Border(this, color, show ? 1f : 0f);
                _caption.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }

            public override bool ContainsPoint(Vector2 localPoint)
            {
                if (!base.ContainsPoint(localPoint)) return false;

                if (_cachedFrame == Time.frameCount && _cachedPoint == localPoint) return _cachedResult;

                _cachedFrame = Time.frameCount;
                _cachedPoint = localPoint;
                _cachedResult = _isOpaque(localPoint, layout.size);
                return _cachedResult;
            }
        }
    }
}
