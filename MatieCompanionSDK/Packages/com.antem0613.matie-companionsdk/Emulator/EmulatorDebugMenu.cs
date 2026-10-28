using System;
using Antem0613.MatieCoreSDK;
using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// キャラクターを右クリックしたときのデバッグ用のメニュー（アプリでは設定ダイアログを開くところ。手順書 E-3・E-5）。
    /// 行動の強制、トリガーの発火、アプリが設定するパラメーター（話している・考えている・エージェントの作業内容）の切り替えができる
    /// </summary>
    sealed class EmulatorDebugMenu
    {
        static readonly Color Background = new Color(0.16f, 0.16f, 0.19f, 0.97f);
        static readonly Color Heading = new Color(0.65f, 0.7f, 0.8f);

        readonly VisualElement _layer;
        readonly EmulatorCharacter _character;
        readonly VisualElement _menu;

        public EmulatorDebugMenu(VisualElement layer, EmulatorCharacter character)
        {
            _layer = layer;
            _character = character;

            _menu = new VisualElement { name = "emulator-debug-menu" };
            _menu.style.position = Position.Absolute;
            _menu.style.backgroundColor = Background;
            _menu.style.paddingTop = 4;
            _menu.style.paddingBottom = 4;
            _menu.style.minWidth = 220;
            EmulatorStyles.Border(_menu, new Color(0.4f, 0.42f, 0.5f), 1f);
            _menu.style.display = DisplayStyle.None;
            _layer.Add(_menu);

            //メニューの外を押したら閉じる
            _layer.panel?.visualTree.RegisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown);
            _layer.RegisterCallback<AttachToPanelEvent>(e => e.destinationPanel.visualTree.RegisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown));
        }

        public bool IsOpen => _menu.style.display == DisplayStyle.Flex;

        /// <summary>指定の位置（ピクセル）にメニューを開く。中身は開くたびに今の状態で作り直す</summary>
        public void Open(Vector2 position)
        {
            Rebuild();
            _menu.style.display = DisplayStyle.Flex;
            _menu.BringToFront();
            _menu.style.left = position.x;
            _menu.style.top = position.y;

            //画面からはみ出さないよう、大きさが決まってから寄せる
            _menu.schedule.Execute(() =>
            {
                var size = _menu.layout.size;
                _menu.style.left = Mathf.Clamp(position.x, 0f, Mathf.Max(0f, Screen.width - size.x));
                _menu.style.top = Mathf.Clamp(position.y, 0f, Mathf.Max(0f, Screen.height - size.y));
            });
        }

        public void Close()
        {
            _menu.style.display = DisplayStyle.None;
        }

        void OnAnyPointerDown(PointerDownEvent e)
        {
            if (!IsOpen) return;
            if (e.target is VisualElement target && _menu.Contains(target)) return;
            Close();
        }

        void Rebuild()
        {
            _menu.Clear();

            AddHeading("行動（GroundAction）");
            AddItem("待機", () => _character.ChangeGroundAction(EmulatorGroundAction.Idle), _character.CurrentAction == EmulatorGroundAction.Idle);
            AddItem("歩き", () => _character.ChangeGroundAction(EmulatorGroundAction.Walk), _character.CurrentAction == EmulatorGroundAction.Walk);
            AddItem("座り", () => _character.ChangeGroundAction(EmulatorGroundAction.Sit), _character.CurrentAction == EmulatorGroundAction.Sit);

            AddHeading("トリガー");
            foreach (var trigger in new[]
                     {
                         CompanionAnimatorParameters.OnClicked, CompanionAnimatorParameters.OnTalkedTo,
                         CompanionAnimatorParameters.OnLanded, CompanionAnimatorParameters.OnSpawned,
                     })
            {
                AddItem(trigger, () => _character.FireTrigger(trigger), false);
            }

            AddHeading("パラメーター");
            AddItem($"IsSpeaking: {OnOff(_character.IsSpeaking)}", () => _character.SetSpeaking(!_character.IsSpeaking), _character.IsSpeaking);
            AddItem($"IsThinking: {OnOff(_character.IsThinking)}", () => _character.SetThinking(!_character.IsThinking), _character.IsThinking);
            AddStepper($"AgentActivity: {_character.AgentActivity}", () => _character.SetAgentActivity(Mathf.Max(0, _character.AgentActivity - 1)),
                () => _character.SetAgentActivity(_character.AgentActivity + 1));

            AddHeading("表示");
            AddItem("拡大率を 1 に戻す", () => _character.SetScale(1f), false);
            AddItem($"キャラクターのウィンドウの枠: {OnOff(EmulatorPrefs.ShowCharacterWindow)}",
                () => EmulatorPrefs.ShowCharacterWindow = !EmulatorPrefs.ShowCharacterWindow, EmulatorPrefs.ShowCharacterWindow);
        }

        static string OnOff(bool value) => value ? "オン" : "オフ";

        void AddHeading(string text)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.style.color = Heading;
            label.style.fontSize = 11;
            label.style.marginTop = 6;
            label.style.marginLeft = 10;
            label.style.marginBottom = 2;
            _menu.Add(label);
        }

        void AddItem(string text, Action action, bool selected)
        {
            var item = Row();
            var label = new Label((selected ? "● " : "　") + text) { pickingMode = PickingMode.Ignore };
            label.style.color = Color.white;
            item.Add(label);
            item.AddManipulator(new Clickable(() =>
            {
                action();
                Close();
            }));
            _menu.Add(item);
        }

        void AddStepper(string text, Action decrease, Action increase)
        {
            var row = Row();
            var label = new Label("　" + text) { pickingMode = PickingMode.Ignore };
            label.style.color = Color.white;
            label.style.flexGrow = 1f;
            row.Add(label);
            //押しても閉じず、表示を作り直す
            row.Add(EmulatorStyles.Button("−", () => { decrease(); Rebuild(); }, new Color(0.3f, 0.3f, 0.36f), Color.white));
            row.Add(EmulatorStyles.Button("＋", () => { increase(); Rebuild(); }, new Color(0.3f, 0.3f, 0.36f), Color.white));
            _menu.Add(row);
        }

        static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = 8;
            row.style.paddingRight = 8;
            row.style.paddingTop = 3;
            row.style.paddingBottom = 3;
            var hover = new Color(0.28f, 0.36f, 0.52f);
            row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = hover);
            row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = new Color(0, 0, 0, 0));
            return row;
        }
    }
}
