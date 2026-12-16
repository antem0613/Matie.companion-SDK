using System;
using Antem0613.MatieCoreSDK;
using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// キャラクターを右クリックしたときのデバッグ用のメニュー（アプリでは設定ダイアログを開くところ。手順書 E-3・E-5）。
    /// 行動の強制、トリガーの発火、アプリが設定するパラメーター（話している・考えている・エージェントの作業内容）の切り替え、返事の感情（表情）の選択ができる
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
            _menu.RegisterCallback<GeometryChangedEvent>(_ => KeepInsideScreen());
            _layer.Add(_menu);

            //メニューの外を押したら閉じる
            _layer.panel?.visualTree.RegisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown);
            _layer.RegisterCallback<AttachToPanelEvent>(e => e.destinationPanel.visualTree.RegisterCallback<PointerDownEvent>(OnAnyPointerDown, TrickleDown.TrickleDown));
        }

        public bool IsOpen => _menu.style.display == DisplayStyle.Flex;

        /// <summary>指定の位置（パネルのピクセル。ポインターのイベントの位置）にメニューを開く。中身は開くたびに今の状態で作り直す</summary>
        public void Open(Vector2 position)
        {
            //疑似デスクトップはパネルの真ん中に置かれるので、デスクトップの座標に直す
            position = _layer.WorldToLocal(position);
            _requested = position;
            Rebuild();
            _menu.style.display = DisplayStyle.Flex;
            _menu.BringToFront();
            _menu.style.left = position.x;
            _menu.style.top = position.y;
        }

        //開くよう頼まれた位置（左上）。大きさが決まるたびに、ここから画面に収まる位置へ寄せる
        Vector2 _requested;

        /// <summary>
        /// メニューが画面（パネル）からはみ出さないよう寄せる。大きさは中身を作ったあとのレイアウトで決まるので、
        /// レイアウトが変わったとき（GeometryChangedEvent）に呼ぶ。右・下にはみ出すなら、押した位置の左・上に開く
        /// </summary>
        void KeepInsideScreen()
        {
            if (!IsOpen) return;

            var size = _menu.layout.size;
            var area = _layer.layout.size;
            if (float.IsNaN(size.x) || float.IsNaN(area.x) || area.x <= 0f) return;

            float left = _requested.x + size.x > area.x ? _requested.x - size.x : _requested.x;
            float top = _requested.y + size.y > area.y ? _requested.y - size.y : _requested.y;
            left = Mathf.Clamp(left, 0f, Mathf.Max(0f, area.x - size.x));
            top = Mathf.Clamp(top, 0f, Mathf.Max(0f, area.y - size.y));

            //同じ値なら書かない（書くとレイアウトが変わり、また呼ばれるため）
            if (!Mathf.Approximately(_menu.resolvedStyle.left, left)) _menu.style.left = left;
            if (!Mathf.Approximately(_menu.resolvedStyle.top, top)) _menu.style.top = top;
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

            AddHeading(_character.HasFace ? "返事の感情（表情）" : "返事の感情（表情の設定なし）");
            foreach (var emotion in CompanionEmotions.All)
            {
                //選んだら、次の返事を待たずにその表情を見せる（次の返事が終わると neutral に戻る）
                AddItem(emotion, () =>
                {
                    EmulatorPrefs.ReplyEmotion = emotion;
                    _character.SetEmotion(CompanionEmotionScores.Single(emotion));
                }, EmulatorPrefs.ReplyEmotion == emotion);
            }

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
