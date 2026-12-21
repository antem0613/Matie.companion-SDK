using Antem0613.MatieCoreSDK;
using UnityEngine;
using UnityEngine.UIElements;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// 会話の模倣（手順書 E-4）。入力欄に入れたテキストを、キャラクターが吹き出しでそのまま返す（オウム返し）。音声は出さない。
    /// 流れはアプリと同じ: 話しかけた（OnTalkedTo）→ 考え中の吹き出し（IsThinking）→ 発話の吹き出し（IsSpeaking）→ 話し終えてから hideDelaySeconds 秒で消す。
    /// 吹き出しの置き方は、アプリの CharacterSpeechBubbleUI と同じ計算をキャラクターのウィンドウの中のピクセルで行う（docs/sdk-emulator.md）。
    /// 表情は、アプリと同じく話し始めるときに返事の感情（デバッグメニューで選ぶ。<see cref="EmulatorPrefs.ReplyEmotion"/>）にし、吹き出しを消すときに neutral に戻す。
    /// 口は、音声がないので返事の文字の母音で動かす（<see cref="EmulatorLipSync"/>）
    /// </summary>
    sealed class EmulatorConversation
    {
        //アプリの値（TTSManager・CharacterSpeechBubbleUI・吹き出しのプレハブ。Character.unity）
        const string ThinkingText = "…";
        const string PlaceholderText = "話しかける";
        const float HideDelaySeconds = 3f;
        const float LayoutIntervalSeconds = 0.2f;
        const float AnchorSize = 100f;
        const float HorizontalScreenMargin = 12f;
        const float EdgeSwitchHysteresis = 36f;
        const float FontSize = 25f;
        //吹き出しの幅の下限（キャラクターの横が狭くても、この幅までは使って折り返す）
        const float MinBubbleWidth = 160f;

        //エミュレーターだけの値（アプリでは LLM の応答と音声の長さで決まる）
        const float ThinkingSeconds = 1.0f;
        const float SpeakingSecondsPerChar = 0.12f;
        const float MinSpeakingSeconds = 1.0f;

        enum Phase { None, Thinking, Speaking, Lingering }

        readonly EmulatorCharacter _character;
        readonly VisualElement _bubbleLayer;
        readonly Bubble _thinking;
        readonly Bubble _speech;
        readonly TextField _input;

        Phase _phase;
        float _phaseEndTime;
        string _pendingText;
        //話している文の、文字ごとの母音（口を閉じる文字は null）と、話し始めた時刻
        string[] _mouthVowels;
        float _speakStartTime;
        float _nextLayoutTime;
        //アプリの _lastResolvedHorizontalEdge（既定は Left）
        CompanionBubbleSide _previousSide = CompanionBubbleSide.Left;

        public EmulatorConversation(EmulatorDesktop desktop, EmulatorCharacter character, VisualElement bubbleLayer)
        {
            _character = character;
            _bubbleLayer = bubbleLayer;
            _thinking = new Bubble(BubbleLook.Thought);
            _speech = new Bubble(BubbleLook.Say);
            _bubbleLayer.Add(_thinking.Root);
            _bubbleLayer.Add(_speech.Root);

            _input = BuildInput(desktop);
        }

        TextField BuildInput(EmulatorDesktop desktop)
        {
            var bar = new VisualElement { name = "emulator-talk" };
            bar.style.position = Position.Absolute;
            //画面の横いっぱいの帯を、タスクバーから少し離して置く
            bar.style.left = 0;
            bar.style.right = 0;
            bar.style.bottom = EmulatorDesktop.TaskbarHeight + 16;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            //アプリの入力欄と同じく、半透明の黒の帯に白い文字
            bar.style.backgroundColor = new Color(0f, 0f, 0f, 0.6f);
            bar.style.paddingLeft = 10;
            bar.style.paddingRight = 6;
            bar.style.paddingTop = 10;
            bar.style.paddingBottom = 10;

            var input = new TextField { name = "emulator-talk-input" };
            input.style.flexGrow = 1;
            input.style.marginRight = 6;
            //テーマがなくても見えるよう、入力の部分に直接スタイルを付ける
            var box = input.Q(className: TextField.inputUssClassName);
            if (box != null)
            {
                box.style.backgroundColor = Color.clear;
                box.style.color = Color.white;
                box.style.paddingLeft = 4;
                box.style.paddingRight = 4;
                box.style.paddingTop = 3;
                box.style.paddingBottom = 3;
                box.style.minHeight = 36;
                box.style.fontSize = 18;
                EmulatorStyles.Border(box, Color.clear, 0f);

                //プレースホルダー。TextField のプレースホルダーは色をテーマで付けるので、自前の文字を重ねる。
                //変換中の文字と重ならないよう、空でもフォーカスがある間は隠す
                var placeholder = new Label(PlaceholderText) { pickingMode = PickingMode.Ignore };
                placeholder.style.position = Position.Absolute;
                placeholder.style.left = 6;
                placeholder.style.top = 0;
                placeholder.style.bottom = 0;
                placeholder.style.unityTextAlign = TextAnchor.MiddleLeft;
                placeholder.style.color = new Color(1f, 1f, 1f, 0.5f);
                placeholder.style.fontSize = 18;
                box.Add(placeholder);

                bool focused = false;
                void Refresh() => placeholder.style.display = !focused && string.IsNullOrEmpty(input.value) ? DisplayStyle.Flex : DisplayStyle.None;
                input.RegisterCallback<FocusInEvent>(_ => { focused = true; Refresh(); });
                input.RegisterCallback<FocusOutEvent>(_ => { focused = false; Refresh(); });
                input.RegisterValueChangedCallback(_ => Refresh());
            }
            input.textSelection.cursorColor = Color.white;
            input.textSelection.selectionColor = new Color(1f, 1f, 1f, 0.35f);
            input.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                Submit();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            bar.Add(input);

            bar.Add(EmulatorStyles.Button("送る", Submit, new Color(1f, 1f, 1f, 0.15f), Color.white));
            desktop.Root.Add(bar);
            return input;
        }

        void Submit()
        {
            string text = _input.value;
            if (string.IsNullOrWhiteSpace(text)) return;

            _input.value = string.Empty;
            Talk(text.Trim());
        }

        /// <summary>話しかける。話している途中なら、アプリと同じく前の発話を止めて新しい応答に移る</summary>
        public void Talk(string text)
        {
            _character.FireTrigger(Antem0613.MatieCoreSDK.CompanionAnimatorParameters.OnTalkedTo);
            if (_phase == Phase.Speaking) _character.SetSpeaking(false);
            _character.SetMouth(0f, null);
            _speech.Hide();

            _pendingText = text;
            _phase = Phase.Thinking;
            _phaseEndTime = Time.time + ThinkingSeconds;
            _character.SetThinking(true);
            _thinking.Show(ThinkingText);
            _nextLayoutTime = 0f;
        }

        public void Update()
        {
            switch (_phase)
            {
                case Phase.Thinking when Time.time >= _phaseEndTime:
                    //話し始めたら考え中は終わり（アプリの TTSManager.Speak）
                    _character.SetThinking(false);
                    _thinking.Hide();
                    _speech.Show(_pendingText);
                    _character.SetSpeaking(true);
                    _character.SetEmotion(CompanionEmotionScores.Single(EmulatorPrefs.ReplyEmotion));
                    _mouthVowels = BuildMouthVowels(_pendingText);
                    _speakStartTime = Time.time;
                    _phase = Phase.Speaking;
                    _phaseEndTime = Time.time + Mathf.Max(MinSpeakingSeconds, _pendingText.Length * SpeakingSecondsPerChar);
                    _nextLayoutTime = 0f;
                    break;
                case Phase.Speaking when Time.time >= _phaseEndTime:
                    //吹き出しは、話し終えてから数えて消す
                    _character.SetSpeaking(false);
                    _character.SetMouth(0f, null);
                    _phase = Phase.Lingering;
                    _phaseEndTime = Time.time + HideDelaySeconds;
                    break;
                case Phase.Lingering when Time.time >= _phaseEndTime:
                    _speech.Hide();
                    _character.SetEmotion(null);
                    _phase = Phase.None;
                    break;
            }

            if (_phase == Phase.Speaking) UpdateMouth();

            if (_phase != Phase.None && Time.unscaledTime >= _nextLayoutTime)
            {
                _nextLayoutTime = Layout() ? Time.unscaledTime + LayoutIntervalSeconds : 0f;
            }
        }

        static string[] BuildMouthVowels(string text)
        {
            var vowels = new string[text?.Length ?? 0];
            string previous = null;
            for (int i = 0; i < vowels.Length; i++)
            {
                vowels[i] = EmulatorLipSync.VowelOf(text[i], previous, i);
                previous = vowels[i];
            }
            return vowels;
        }

        /// <summary>1 文字ずつ、母音の口を開いて閉じる（文字の真ん中でいちばん開く）</summary>
        void UpdateMouth()
        {
            if (_mouthVowels == null || _mouthVowels.Length == 0) return;

            float t = (Time.time - _speakStartTime) / SpeakingSecondsPerChar;
            int index = Mathf.FloorToInt(t);
            if (index >= _mouthVowels.Length)
            {
                _character.SetMouth(0f, null);
                return;
            }

            float phase = t - index;
            _character.SetMouth(0.35f + 0.65f * Mathf.Sin(phase * Mathf.PI), _mouthVowels[index]);
        }

        /// <summary>
        /// 吹き出しを置く（アプリの CharacterSpeechBubbleUI.ApplyEdgeLayout。Character.unity の設定は、置く辺は Left を優先・
        /// 幅による左右の切り替えあり・右に置くときは背景を反転・edgeOffset と余白は 0）。座標は吹き出しの層のピクセル（ウィンドウの大きさ・下が 0。<see cref="EmulatorCharacter.BubbleLayerSize"/>）。吹き出しの大きさは拡大率によらない。
        /// 吹き出しの基準点があれば、その側の基準点にしっぽの先（吹き出しの右下の角。右置きは反転して左下の角）を合わせる。
        /// なければ、頭の高さに 100 ピクセル四方の基準を置き、左置きは基準の左端をキャラクターの左端に、右置きは基準の右端を右端に合わせて、
        /// 基準の内側の下の角をしっぽの先にする
        /// </summary>
        /// <returns>置けたか（出したばかりで大きさがまだ決まっていなければ false。次のフレームでやり直す）</returns>
        bool Layout()
        {
            var bubble = _speech.IsVisible ? _speech : _thinking.IsVisible ? _thinking : null;
            if (bubble == null) return true;

            //位置は描画のピクセルで求め、吹き出しの層の座標（ウィンドウの大きさ）にする。アプリの Canvas のピクセルで決まっている
            //キャラクターまわりの長さ（基準の大きさ）は、ウィンドウに合わせて伸ばす。吹き出しの大きさは伸ばさない
            var canvas = _character.BubbleLayerSize;
            float stretch = canvas.x / Mathf.Max(1f, _character.CanvasSize.x);
            float k = _character.CanvasPerRenderPixel * stretch;
            float anchor = AnchorSize * stretch;
            Vector2 leftTip, rightTip;
            bool hasLeft, hasRight;
            if (_character.HasBubbleAnchor)
            {
                hasLeft = _character.TryGetBubbleTip(CompanionBubbleSide.Left, out leftTip);
                hasRight = _character.TryGetBubbleTip(CompanionBubbleSide.Right, out rightTip);
                leftTip *= k;
                rightTip *= k;
            }
            else
            {
                if (!_character.TryGetCharacterScreenRect(out var characterRect, out var head)) return true;
                float bottom = head.y * k - anchor * 0.5f;
                leftTip = new Vector2(Mathf.Max(0f, characterRect.xMin * k) + anchor, bottom);
                rightTip = new Vector2(Mathf.Min(canvas.x, characterRect.xMax * k) - anchor, bottom);
                hasLeft = hasRight = true;
            }
            if (!hasLeft && !hasRight) return true;

            float screenWidth = canvas.x;

            //幅はウィンドウの中でキャラクターの横に入るまで。長い文は折り返す。上限を変えたら、大きさが決まる次のフレームで置く
            float maxWidth = EmulatorRules.MaxBubbleWidth(hasLeft, Mathf.Max(0f, leftTip.x), hasRight, Mathf.Max(0f, screenWidth - rightTip.x),
                HorizontalScreenMargin, MinBubbleWidth, screenWidth);
            if (bubble.SetMaxWidth(maxWidth)) return false;

            var size = bubble.Root.layout.size;
            if (float.IsNaN(size.x) || size.x <= 0f) return false;
            var side = CompanionBubblePlacement.Resolve(hasLeft, hasRight,
                Mathf.Max(0f, leftTip.x), Mathf.Max(0f, screenWidth - rightTip.x),
                size.x + HorizontalScreenMargin, EdgeSwitchHysteresis, _previousSide);
            _previousSide = side;
            bool right = side == CompanionBubbleSide.Right;
            var tip = right ? rightTip : leftTip;

            //描画のピクセル（下が 0）から、要素の座標（上が 0）へ
            bubble.Root.style.left = right ? tip.x : tip.x - size.x;
            bubble.Root.style.top = canvas.y - (tip.y + size.y);
            bubble.SetFlipped(right);
            bubble.Root.style.visibility = Visibility.Visible;
            return true;
        }

        /// <summary>
        /// 吹き出しの見た目（アプリの Say・Thought のプレハブの値）。
        /// 背景は 9 スライスの画像（Image の Pixels Per Unit Multiplier 1.5 = スライスを 1/1.5 倍）、影は TrueShadow（黒 60%・下へ 5 ピクセル）、
        /// 文字は M+ の 25 ポイント。吹き出しは文の 1 行の幅に広がり、ウィンドウの中でキャラクターの横に入る幅（<see cref="EmulatorRules.MaxBubbleWidth"/>）を超えると折り返す
        /// </summary>
        sealed class BubbleLook
        {
            public string Sprite;
            //TMP の文字の余白（左・上・右・下）
            public Vector4 TextMargin;
            public float MinHeight;
            //考え中の小さな丸（Thought の子の Image）。右下の角からの位置（右・下）と大きさ。null ならなし
            public string Decoration;
            public Rect DecorationRect;

            public static readonly BubbleLook Say = new BubbleLook
            {
                Sprite = "speechBubble.png",
                TextMargin = new Vector4(6.9f, 4.16f, 19.32f, 4.07f),
                MinHeight = 30f,
            };

            //丸は アンカー (1,0)・位置 (11.74, 8)・ピボット (1, 0.5)・大きさ 40.24×16・拡大 1.3
            public static readonly BubbleLook Thought = new BubbleLook
            {
                Sprite = "thoughtBubble.png",
                TextMargin = new Vector4(7f, 5f, 7f, 5f),
                MinHeight = 0f,
                Decoration = "thoughtBubble_2.png",
                DecorationRect = new Rect(-11.74f, 8f - 16f * 1.3f * 0.5f, 40.24f * 1.3f, 16f * 1.3f),
            };
        }

        /// <summary>吹き出し 1 つ（影・背景・飾りと文字）</summary>
        sealed class Bubble
        {
            const float SliceScale = 1f / 1.5f;
            const float ShadowOffset = 5f;
            static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.6f);

            readonly Label _text;
            readonly VisualElement _background;
            readonly Vector4 _textMargin;

            public VisualElement Root { get; }
            public bool IsVisible => Root.style.display == DisplayStyle.Flex;

            public Bubble(BubbleLook look)
            {
                Root = new VisualElement { pickingMode = PickingMode.Ignore };
                Root.style.position = Position.Absolute;
                Root.style.display = DisplayStyle.None;
                Root.style.minHeight = look.MinHeight;
                Root.style.justifyContent = Justify.Center;

                //背景（影・本体・飾り）。右に置くときは真ん中を軸に左右反転する
                var background = _background = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                Root.Add(background);

                var sprite = EmulatorBubbleAssets.LoadSprite(look.Sprite);
                var shadow = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                shadow.style.top = ShadowOffset;
                shadow.style.bottom = -ShadowOffset;
                SetImage(shadow, sprite, ShadowColor);
                background.Add(shadow);

                var body = Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                SetImage(body, sprite, Color.white);
                background.Add(body);

                if (look.Decoration != null)
                {
                    var decoration = new VisualElement { pickingMode = PickingMode.Ignore };
                    decoration.style.position = Position.Absolute;
                    decoration.style.right = look.DecorationRect.x;
                    decoration.style.bottom = look.DecorationRect.y;
                    decoration.style.width = look.DecorationRect.width;
                    decoration.style.height = look.DecorationRect.height;
                    SetImage(decoration, EmulatorBubbleAssets.LoadSprite(look.Decoration), Color.white);
                    background.Add(decoration);
                }

                _text = new Label { pickingMode = PickingMode.Ignore };
                _text.style.color = Color.black;
                _text.style.fontSize = FontSize;
                _text.style.whiteSpace = WhiteSpace.Normal;
                _text.style.unityTextAlign = TextAnchor.MiddleLeft;
                var font = EmulatorBubbleAssets.Font;
                if (font != null) _text.style.unityFontDefinition = FontDefinition.FromFont(font);
                _text.style.marginLeft = 0;
                _text.style.marginRight = 0;
                _text.style.marginTop = 0;
                _text.style.marginBottom = 0;
                _textMargin = look.TextMargin;
                _text.style.paddingTop = look.TextMargin.y;
                _text.style.paddingBottom = look.TextMargin.w;
                Root.Add(_text);
                SetFlipped(false);
            }

            /// <summary>背景を左右反転し、文字の左右の余白も入れ替える（文字は反転しない。アプリの FlipTextMargin）</summary>
            public void SetFlipped(bool flipped)
            {
                _background.style.scale = new Scale(new Vector3(flipped ? -1f : 1f, 1f, 1f));
                _text.style.paddingLeft = flipped ? _textMargin.z : _textMargin.x;
                _text.style.paddingRight = flipped ? _textMargin.x : _textMargin.z;
            }

            /// <summary>幅の上限を変える。変えたら true（大きさは次のレイアウトで決まる）</summary>
            public bool SetMaxWidth(float maxWidth)
            {
                var current = Root.style.maxWidth;
                if (current.keyword == StyleKeyword.Undefined && Mathf.Abs(current.value.value - maxWidth) < 0.5f) return false;
                Root.style.maxWidth = maxWidth;
                return true;
            }

            static VisualElement Fill(VisualElement element)
            {
                element.style.position = Position.Absolute;
                element.style.left = 0;
                element.style.right = 0;
                element.style.top = 0;
                element.style.bottom = 0;
                return element;
            }

            static void SetImage(VisualElement element, Sprite sprite, Color tint)
            {
                if (sprite == null)
                {
                    //画像が読めないときは、白い四角で代わりにする
                    element.style.backgroundColor = tint;
                    return;
                }
                element.style.backgroundImage = new StyleBackground(sprite);
                element.style.unityBackgroundImageTintColor = tint;
                element.style.unitySliceScale = SliceScale;
            }

            public void Show(string text)
            {
                _text.text = text ?? string.Empty;
                Root.style.display = DisplayStyle.Flex;
                //大きさが決まって置き直すまでは見せない（前の位置に一瞬出ないように）
                Root.style.visibility = Visibility.Hidden;
            }

            public void Hide()
            {
                _text.text = string.Empty;
                Root.style.display = DisplayStyle.None;
            }
        }
    }
}
