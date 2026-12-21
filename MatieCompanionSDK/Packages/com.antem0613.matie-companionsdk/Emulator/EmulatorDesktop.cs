using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// 疑似デスクトップ（壁紙・タスクバー・ウィンドウ）。UI Toolkit で Game ビュー全体に描く（docs/sdk-emulator.md）。
    /// 座標は疑似デスクトップのピクセル（左上が原点、下が正）。疑似デスクトップの大きさはモニターの解像度にし、Game ビューに収まるよう縮めて表示する
    /// （キャラクターのウィンドウの大きさはアプリと同じピクセルなので、Game ビューのピクセルのままでは画面に対して大きく見えるため）。
    /// Game ビューの縦横比によらず、モニターと同じ縦横比のデスクトップ全体を映し、余った部分は黒く塗る。
    /// キャラクターのウィンドウは、いつもほかのウィンドウより手前に置く（アプリは常に最前面）
    /// </summary>
    [DisallowMultipleComponent]
    public class EmulatorDesktop : MonoBehaviour
    {
        public const float TaskbarHeight = 48f;

        static readonly Color WallpaperTop = new Color(0.16f, 0.27f, 0.45f);
        static readonly Color WallpaperBottom = new Color(0.36f, 0.55f, 0.72f);
        static readonly Color TaskbarColor = new Color(0.12f, 0.12f, 0.14f, 0.96f);
        static readonly Color WindowColor = new Color(0.97f, 0.97f, 0.98f);
        static readonly Color TitleColor = new Color(0.86f, 0.88f, 0.92f);
        static readonly Color ActiveTitleColor = new Color(0.72f, 0.80f, 0.94f);

        readonly List<PseudoWindow> _windows = new List<PseudoWindow>();
        readonly List<Rect> _visibleRects = new List<Rect>();
        UIDocument _document;
        VisualElement _windowLayer;
        VisualElement _taskbarButtons;
        int _windowCount;

        /// <summary>キャラクターのウィンドウを置く層（ウィンドウより手前）</summary>
        public VisualElement CharacterLayer { get; private set; }

        /// <summary>壁紙の上（ウィンドウやキャラクターの下）に、操作の説明などを置く層</summary>
        public VisualElement OverlayLayer { get; private set; }

        /// <summary>疑似デスクトップの要素（大きさはモニターの解像度）。デスクトップに置くものは、ここに入れる</summary>
        public VisualElement Root => _surface;

        //パネル全体（Game ビュー全体）。疑似デスクトップを真ん中に置き、まわりは黒い帯にする
        VisualElement PanelRoot => _document != null ? _document.rootVisualElement : null;
        VisualElement _surface;

        /// <summary>モニターの解像度。キャラクターのウィンドウの大きさの上限に使う（Game ビューによらない）</summary>
        public Vector2 Resolution { get; private set; }

        /// <summary>疑似デスクトップの幅・高さ（ピクセル）。モニターの解像度と同じ（Game ビューの大きさ・縦横比によらない）</summary>
        public Vector2 ScreenSize => Resolution;

        /// <summary>タスクバーの上端（アプリの作業領域の下端。地面）</summary>
        public float GroundY => ScreenSize.y - TaskbarHeight;

        /// <summary>表示中のウィンドウの矩形（手前から奥の順）</summary>
        public IReadOnlyList<Rect> VisibleWindowRects
        {
            get
            {
                _visibleRects.Clear();
                for (int i = _windows.Count - 1; i >= 0; i--)
                {
                    if (!_windows[i].IsMinimized) _visibleRects.Add(_windows[i].Rect);
                }
                return _visibleRects;
            }
        }

        /// <summary>表示中のウィンドウ（VisibleWindowRects と同じ順）</summary>
        public PseudoWindow VisibleWindowAt(int index)
        {
            int visible = 0;
            for (int i = _windows.Count - 1; i >= 0; i--)
            {
                if (_windows[i].IsMinimized) continue;
                if (visible == index) return _windows[i];
                visible++;
            }
            return null;
        }

        void Awake()
        {
            //アプリはモニターのピクセルで動くので、疑似デスクトップの大きさをモニターの解像度にし、Game ビューに収まるよう縮める（縦横比は変えない）
            var monitor = Screen.currentResolution;
            Resolution = monitor.width > 0 && monitor.height > 0 ? new Vector2(monitor.width, monitor.height) : new Vector2(1920f, 1080f);

            var panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.name = "CompanionEmulatorPanel";
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(Mathf.RoundToInt(Resolution.x), Mathf.RoundToInt(Resolution.y));
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            panel.sortingOrder = 100;
            panel.clearColor = true;
            panel.colorClearValue = Color.black;

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = panel;
        }

        void Start()
        {
            //Build を呼ばれる前に中身がまだなければ組み立てる
            if (CharacterLayer == null) Build();
        }

        /// <summary>デスクトップを組み立てる（最初のウィンドウ 2 つ・タスクバー）</summary>
        public void Build()
        {
            var panelRoot = PanelRoot;
            if (panelRoot == null) return;

            panelRoot.Clear();
            panelRoot.style.flexGrow = 1f;
            panelRoot.style.justifyContent = Justify.Center;
            panelRoot.style.alignItems = Align.Center;
            panelRoot.style.backgroundColor = Color.black;

            var root = new VisualElement { name = "desktop" };
            root.style.width = Resolution.x;
            root.style.height = Resolution.y;
            root.style.flexShrink = 0f;
            root.style.overflow = Overflow.Hidden;
            panelRoot.Add(root);
            _surface = root;

            root.style.unityFontDefinition = FontDefinition.FromFont(EmulatorStyles.Font);
            root.style.fontSize = 13;

            var wallpaper = new VisualElement { name = "wallpaper", pickingMode = PickingMode.Ignore };
            wallpaper.style.position = Position.Absolute;
            wallpaper.style.left = 0;
            wallpaper.style.top = 0;
            wallpaper.style.right = 0;
            wallpaper.style.bottom = 0;
            wallpaper.style.backgroundImage = EmulatorStyles.VerticalGradient(WallpaperTop, WallpaperBottom);
            root.Add(wallpaper);

            OverlayLayer = FullLayer("overlay");
            root.Add(OverlayLayer);

            _windowLayer = FullLayer("windows");
            root.Add(_windowLayer);

            root.Add(BuildTaskbar());

            CharacterLayer = FullLayer("character");
            root.Add(CharacterLayer);

            _windows.Clear();
            _windowCount = 0;
            var size = ScreenSize;
            AddWindow(new Rect(size.x * 0.12f, size.y * 0.30f, size.x * 0.34f, size.y * 0.40f));
            AddWindow(new Rect(size.x * 0.52f, size.y * 0.18f, size.x * 0.30f, size.y * 0.34f));
        }

        static VisualElement FullLayer(string name)
        {
            var layer = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            layer.style.position = Position.Absolute;
            layer.style.left = 0;
            layer.style.top = 0;
            layer.style.right = 0;
            layer.style.bottom = 0;
            return layer;
        }

        VisualElement BuildTaskbar()
        {
            var bar = new VisualElement { name = "taskbar" };
            bar.style.position = Position.Absolute;
            bar.style.left = 0;
            bar.style.right = 0;
            bar.style.bottom = 0;
            bar.style.height = TaskbarHeight;
            bar.style.backgroundColor = TaskbarColor;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.paddingLeft = 8;

            bar.Add(EmulatorStyles.TaskbarButton("＋ ウィンドウ", () => AddWindow(DefaultNewWindowRect())));

            _taskbarButtons = new VisualElement();
            _taskbarButtons.style.flexDirection = FlexDirection.Row;
            bar.Add(_taskbarButtons);
            return bar;
        }

        Rect DefaultNewWindowRect()
        {
            float offset = 40f * (_windowCount % 6);
            var size = ScreenSize;
            return new Rect(size.x * 0.25f + offset, size.y * 0.15f + offset, size.x * 0.3f, size.y * 0.3f);
        }

        /// <summary>疑似ウィンドウを追加して、最前面にする</summary>
        public PseudoWindow AddWindow(Rect rect)
        {
            _windowCount++;
            var window = new PseudoWindow(this, $"ウィンドウ {_windowCount}", rect);
            _windows.Add(window);
            _windowLayer.Add(window.Element);
            _taskbarButtons.Add(window.TaskbarButton);
            BringToFront(window);
            return window;
        }

        internal void BringToFront(PseudoWindow window)
        {
            _windows.Remove(window);
            _windows.Add(window);
            window.Element.BringToFront();
            for (int i = 0; i < _windows.Count; i++)
            {
                _windows[i].SetActiveLook(i == _windows.Count - 1);
            }
        }

        internal void Close(PseudoWindow window)
        {
            _windows.Remove(window);
            window.Element.RemoveFromHierarchy();
            window.TaskbarButton.RemoveFromHierarchy();
        }

        /// <summary>
        /// 疑似ウィンドウ。タイトルバーで移動、右下の角で大きさを変える。最小化・閉じるのボタンと、タスクバーのボタンを持つ
        /// </summary>
        public sealed class PseudoWindow
        {
            const float TitleHeight = 28f;
            const float MinSize = 80f;

            readonly EmulatorDesktop _desktop;
            readonly VisualElement _title;
            bool _minimized;
            //レイアウトの計算を待たずに使えるよう、矩形は自分で持つ
            Rect _rect;

            public VisualElement Element { get; }
            public VisualElement TaskbarButton { get; }
            public bool IsMinimized => _minimized;

            public Rect Rect
            {
                get => _rect;
                set
                {
                    _rect = new Rect(value.x, value.y, Mathf.Max(MinSize, value.width), Mathf.Max(MinSize, value.height));
                    Element.style.left = _rect.x;
                    Element.style.top = _rect.y;
                    Element.style.width = _rect.width;
                    Element.style.height = _rect.height;
                }
            }

            internal PseudoWindow(EmulatorDesktop desktop, string title, Rect rect)
            {
                _desktop = desktop;

                Element = new VisualElement { name = title };
                Element.style.position = Position.Absolute;
                Element.style.backgroundColor = WindowColor;
                EmulatorStyles.Border(Element, new Color(0.45f, 0.48f, 0.55f), 1f);
                Rect = rect;
                Element.RegisterCallback<PointerDownEvent>(_ => _desktop.BringToFront(this), TrickleDown.TrickleDown);

                _title = new VisualElement();
                _title.style.height = TitleHeight;
                _title.style.flexDirection = FlexDirection.Row;
                _title.style.alignItems = Align.Center;
                _title.style.paddingLeft = 8;
                var label = new Label(title) { pickingMode = PickingMode.Ignore };
                label.style.flexGrow = 1f;
                _title.Add(label);
                _title.Add(EmulatorStyles.TitleButton("―", SetMinimized));
                _title.Add(EmulatorStyles.TitleButton("×", () => _desktop.Close(this)));
                _title.AddManipulator(new DragManipulator(delta =>
                {
                    var r = Rect;
                    Rect = new Rect(r.x + delta.x, r.y + delta.y, r.width, r.height);
                }));
                Element.Add(_title);

                var body = new Label("ドラッグで移動、右下の角で大きさを変えられます。キャラクターはウィンドウの上端に着地します。")
                    { pickingMode = PickingMode.Ignore };
                body.style.whiteSpace = WhiteSpace.Normal;
                body.style.color = new Color(0.35f, 0.35f, 0.4f);
                body.style.marginLeft = 10;
                body.style.marginRight = 10;
                body.style.marginTop = 8;
                Element.Add(body);

                var grip = new VisualElement();
                grip.style.position = Position.Absolute;
                grip.style.right = 0;
                grip.style.bottom = 0;
                grip.style.width = 16;
                grip.style.height = 16;
                grip.style.backgroundColor = new Color(0.7f, 0.72f, 0.78f);
                grip.AddManipulator(new DragManipulator(delta =>
                {
                    var r = Rect;
                    Rect = new Rect(r.x, r.y, r.width + delta.x, r.height + delta.y);
                }));
                Element.Add(grip);

                TaskbarButton = EmulatorStyles.TaskbarButton(title, () =>
                {
                    if (_minimized) Restore();
                    else SetMinimized();
                });
            }

            internal void SetActiveLook(bool active)
            {
                _title.style.backgroundColor = active ? ActiveTitleColor : TitleColor;
            }

            void SetMinimized()
            {
                _minimized = true;
                Element.style.display = DisplayStyle.None;
                TaskbarButton.style.opacity = 0.6f;
            }

            void Restore()
            {
                _minimized = false;
                Element.style.display = DisplayStyle.Flex;
                TaskbarButton.style.opacity = 1f;
                _desktop.BringToFront(this);
            }
        }

        /// <summary>
        /// 押したまま動かした量を渡す（ウィンドウの移動・大きさの変更に使う）
        /// </summary>
        sealed class DragManipulator : PointerManipulator
        {
            readonly System.Action<Vector2> _onDrag;
            bool _dragging;
            Vector2 _last;

            public DragManipulator(System.Action<Vector2> onDrag)
            {
                _onDrag = onDrag;
            }

            protected override void RegisterCallbacksOnTarget()
            {
                target.RegisterCallback<PointerDownEvent>(OnDown);
                target.RegisterCallback<PointerMoveEvent>(OnMove);
                target.RegisterCallback<PointerUpEvent>(OnUp);
            }

            protected override void UnregisterCallbacksFromTarget()
            {
                target.UnregisterCallback<PointerDownEvent>(OnDown);
                target.UnregisterCallback<PointerMoveEvent>(OnMove);
                target.UnregisterCallback<PointerUpEvent>(OnUp);
            }

            void OnDown(PointerDownEvent e)
            {
                if (e.button != 0) return;
                _dragging = true;
                _last = e.position;
                target.CapturePointer(e.pointerId);
                e.StopPropagation();
            }

            void OnMove(PointerMoveEvent e)
            {
                if (!_dragging || !target.HasPointerCapture(e.pointerId)) return;
                Vector2 position = e.position;
                _onDrag(position - _last);
                _last = position;
            }

            void OnUp(PointerUpEvent e)
            {
                if (!_dragging) return;
                _dragging = false;
                target.ReleasePointer(e.pointerId);
            }
        }
    }
}
