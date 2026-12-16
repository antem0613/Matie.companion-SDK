using System;
using System.Collections.Generic;
using System.IO;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// キャラクタープレハブと CompanionDescripter の内容（名前・呼び名・性格設定プロンプト・
/// ポートレート・TTS プロファイル）から AssetBundle を作り、マニフェスト・ポートレートとともに
/// キャラクターのパッケージ（.cmpn。DesktopAgent の spec/sdk.md §2・§4）として出力するエディタウィンドウ。
/// DesktopAgent では設定画面のキャラクターのページから追加する。
/// キャラクターの UUID は初回のエクスポートで発行し、ターゲットの CompanionDescripter に保存する。
/// エクスポートのたびに、入力内容も CompanionDescripter に書き戻す（次回に読み込めるように）。
///
/// シェーダーに関する設計方針（VRChat のアバター用カスタムシェーダーと同様の考え方）:
/// マテリアルが参照するシェーダー・テクスチャ等は <see cref="CollectDependencyAssetPaths"/> で
/// 依存関係として収集され、実体（コンパイル済みの値）としてこの AssetBundle 内に同梱される。
/// Unity の MonoBehaviour スクリプト（C# の型）と異なり、シェーダーはリフレクションによる
/// 型解決を必要としないため、DesktopAgent 側に同名・同一のシェーダー資産やパッケージが
/// インストールされている必要はなく、ユーザーが任意にインポートした独自シェーダーでも
/// そのまま読み込み・描画できる。唯一の実務上の制約は、シェーダーが対象とする
/// レンダーパイプライン（DesktopAgent は Universal Render Pipeline を使用）が一致していることと、
/// シェーダーを <c>Shader.Find(name)</c> のようにスクリプトから動的参照していないことである。
/// エクスポート後の <see cref="VerifyBundleAssets"/> はこれらを検証し、問題があれば警告する。
/// </summary>
public class CompanionSDK_Exporter : EditorWindow
{
    [SerializeField]
    private VisualTreeAsset m_VisualTreeAsset = default;

    [SerializeField] VisualTreeAsset m_ErrorItem;

    VisualElement m_ErrorListContainer;

    private const string GeneratedAssetsFolder = "Assets/CompanionSDKGenerated/Portraits";
    private const int PortraitCaptureSize = 512;
    private const int PortraitFinalSize = 150;
    private const string ExportedBundleFileName = CharacterPackage.BundleFileName;
    /// <summary>
    /// バンドル内で companion_data（JSON）に割り当てる固定のアセット名。
    /// DesktopAgent 側も MatieCoreSDK の同じ定数を使う（文字列の一致のみが必要であり、GUID 等の同期は不要）。
    /// </summary>
    private const string CompanionDataAssetName = CharacterPackage.CompanionDataAssetName;
    /// <summary>DesktopAgent が採用しているレンダーパイプライン（Universal Render Pipeline）の RenderPipeline タグ値。</summary>
    private const string ExpectedRenderPipelineTag = "UniversalPipeline";

    private ObjectField m_TargetField;
    private Label m_UuidLabel;
    private Image m_PortraitImage;
    private TextField m_NameField;
    private TextField m_CallNameField;
    private VisualElement m_WakeWordList;
    private Button m_AddWakeWordButton;
    private TextField m_PersonalityField;
    private TextField m_GreetingsField;
    private DropdownField m_TtsServiceField;
    private TextField m_TtsSpeakerField;
    private IntegerField m_TtsStyleField;
    private DropdownField m_AgentServiceField;
    private DropdownField m_CacheField;
    private Button m_RestoreCacheButton;
    private Label m_AppDataLabel;
    private Button m_AppDataReloadButton;
    private Button m_AppDataFolderButton;
    private Button m_CaptureButton;
    private Button m_LoadButton;
    private Button m_ExportButton;

    /// <summary>DesktopAgent のデータフォルダを手で選んだときに保存する EditorPrefs のキー（空なら自動で探す）。</summary>
    private const string AppDataFolderPrefKey = "Matie.CompanionSDK.DesktopAgentDataFolder";

    // DesktopAgent のデータ（登録済みのサービスと読み込み済みのキャラクター）。ウィンドウを作るたびに読み直す
    private DesktopAgentAppData _appData = new DesktopAgentAppData();
    private string _appDataFolder;
    // サービスの選択肢に対応する id（0 番目は「指定しない」の空文字）
    private readonly List<string> _ttsServiceIds = new List<string>();
    private readonly List<string> _agentServiceIds = new List<string>();
    private List<CompanionExportCache.Entry> _cacheEntries = new List<CompanionExportCache.Entry>();

    [SerializeField] private GameObject _target;
    [SerializeField] private Texture2D _portraitTexture;
    [SerializeField] private string _nameValue = string.Empty;
    [SerializeField] private string _callNameValue = string.Empty;
    [SerializeField] private List<WakeWord> _wakeWords = new List<WakeWord>();
    [SerializeField] private string _personalityValue = string.Empty;
    // 出現時のあいさつ（1 行に 1 つ）
    [SerializeField] private string _greetingsValue = string.Empty;
    // エンジンはアプリのサービスの設定で決まるため入力欄はない。読み込んだ値をそのまま書き戻す
    [SerializeField] private CompanionDescripter.TtsEngine _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
    [SerializeField] private string _ttsServiceValue = string.Empty;
    [SerializeField] private string _ttsSpeakerValue = string.Empty;
    [SerializeField] private int _ttsStyleValue = 0;
    [SerializeField] private string _agentServiceValue = string.Empty;
    /// <summary>以前のエクスポートから読み込んだ UUID。次のエクスポートでターゲットの UUID にする（空なら使わない）。</summary>
    [SerializeField] private string _pendingUuid = string.Empty;
    private bool _lastValidationHasCritical;

    public enum ErrorLevel{
        Safe,
        Warning,
        Critical
    }

    public struct ErrorContent
    {
        public string message;
        public ErrorLevel level;

        public ErrorContent(string _message, ErrorLevel _level){
            message = _message;
            level = _level;
        }
    }


    [MenuItem("Matie.companion/Matie-CompanionSDK")]
    public static void ShowExample()
    {
        CompanionSDK_Exporter wnd = GetWindow<CompanionSDK_Exporter>();
        wnd.titleContent = new GUIContent("CompanionSDK_Exporter");
    }

    public void CreateGUI()
    {
        // Each editor window contains a root VisualElement object
        VisualElement root = rootVisualElement;

        // Instantiate UXML
        VisualElement labelFromUXML = m_VisualTreeAsset.Instantiate();
        // TemplateContainer はデフォルトでは内容に合わせたサイズになり、ウィンドウいっぱいに広がらない。
        // Footer をウィンドウの下辺まで届かせるため、ウィンドウ全体に伸縮させる。
        labelFromUXML.style.flexGrow = 1;
        root.Add(labelFromUXML);

        m_TargetField = root.Q<ObjectField>("target-model-field");
        m_UuidLabel = root.Q<Label>("character-uuid-label");
        m_PortraitImage = root.Q<Image>("portrait-image");
        m_NameField = root.Q<TextField>("name-field");
        m_CallNameField = root.Q<TextField>("call-name-field");
        m_WakeWordList = root.Q<VisualElement>("wake-word-list");
        m_AddWakeWordButton = root.Q<Button>("add-wake-word-button");
        m_PersonalityField = root.Q<TextField>("personality-field");
        m_GreetingsField = root.Q<TextField>("greetings-field");
        m_TtsServiceField = root.Q<DropdownField>("tts-service-field");
        m_TtsSpeakerField = root.Q<TextField>("tts-speaker-field");
        m_TtsStyleField = root.Q<IntegerField>("tts-style-field");
        m_AgentServiceField = root.Q<DropdownField>("agent-service-field");
        m_CacheField = root.Q<DropdownField>("export-cache-field");
        m_RestoreCacheButton = root.Q<Button>("restore-cache-button");
        m_AppDataLabel = root.Q<Label>("app-data-label");
        m_AppDataReloadButton = root.Q<Button>("app-data-reload-button");
        m_AppDataFolderButton = root.Q<Button>("app-data-folder-button");
        m_CaptureButton = root.Q<Button>("capture-portrait-button");
        m_LoadButton = root.Q<Button>("load-portrait-button");
        m_ExportButton = root.Q<Button>("export-button");

        m_ErrorListContainer = root.Q<VisualElement>("errorlist-container");

        if (m_TargetField != null) m_TargetField.RegisterValueChangedCallback(OnTargetChanged);
        if (m_NameField != null) m_NameField.RegisterValueChangedCallback(evt => { _nameValue = evt.newValue; Validate(); });
        if (m_CallNameField != null) m_CallNameField.RegisterValueChangedCallback(evt => { _callNameValue = evt.newValue; Validate(); });
        if (m_AddWakeWordButton != null) m_AddWakeWordButton.clicked += OnAddWakeWordClicked;
        if (m_PersonalityField != null) m_PersonalityField.RegisterValueChangedCallback(evt => { _personalityValue = evt.newValue; Validate(); });
        if (m_GreetingsField != null) m_GreetingsField.RegisterValueChangedCallback(evt => { _greetingsValue = evt.newValue; Validate(); });
        if (m_TtsServiceField != null) m_TtsServiceField.RegisterValueChangedCallback(_ => { _ttsServiceValue = SelectedServiceId(m_TtsServiceField, _ttsServiceIds); Validate(); });
        if (m_TtsSpeakerField != null) m_TtsSpeakerField.RegisterValueChangedCallback(evt => { _ttsSpeakerValue = evt.newValue; Validate(); });
        if (m_TtsStyleField != null) m_TtsStyleField.RegisterValueChangedCallback(evt => _ttsStyleValue = evt.newValue);
        if (m_AgentServiceField != null) m_AgentServiceField.RegisterValueChangedCallback(_ => { _agentServiceValue = SelectedServiceId(m_AgentServiceField, _agentServiceIds); Validate(); });
        if (m_RestoreCacheButton != null) m_RestoreCacheButton.clicked += OnRestoreCacheClicked;
        if (m_AppDataReloadButton != null) m_AppDataReloadButton.clicked += () => { LoadAppData(); ApplyValuesToFields(); Validate(); };
        if (m_AppDataFolderButton != null) m_AppDataFolderButton.clicked += OnChooseAppDataFolderClicked;

        if (m_CaptureButton != null) m_CaptureButton.clicked += OnCapturePortraitClicked;
        if (m_LoadButton != null) m_LoadButton.clicked += OnLoadPortraitFromFileClicked;
        if (m_ExportButton != null) m_ExportButton.clicked += OnExportClicked;

        LoadAppData();
        RefreshCacheList();

        // ウィンドウが再生成された場合（出力後、タブ切替、ドメインリロード等）でも、
        // 保持していた入力内容・ターゲット・ポートレート画像をそのまま復元する
        m_TargetField?.SetValueWithoutNotify(_target);
        ApplyValuesToFields();
        Validate();
    }

    // ─── DesktopAgent のデータ（サービス・読み込み済みのキャラクター） ────────────────

    /// <summary>
    /// DesktopAgent のデータフォルダから、登録済みのサービスと読み込み済みのキャラクターを読む（spec/sdk.md §2.4）。
    /// フォルダは手で選んだもの（EditorPrefs）を優先し、なければ LocalLow から探す。
    /// </summary>
    private void LoadAppData()
    {
        string chosen = EditorPrefs.GetString(AppDataFolderPrefKey, string.Empty);
        _appDataFolder = !string.IsNullOrEmpty(chosen) && Directory.Exists(chosen)
            ? chosen
            : DesktopAgentDataLayout.FindDataFolder(GetLocalLowPath());
        _appData = _appDataFolder != null ? DesktopAgentAppData.Load(_appDataFolder) : new DesktopAgentAppData();

        foreach (var problem in _appData.Problems)
        {
            Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: DesktopAgent のデータを読めませんでした: {problem}");
        }

        if (m_AppDataLabel != null)
        {
            m_AppDataLabel.text = _appDataFolder == null
                ? "DesktopAgent のデータ: 見つかりません（サービスは選べません。DesktopAgent を一度起動するか、フォルダを選んでください）"
                : $"DesktopAgent のデータ: {_appDataFolder}（サービス {_appData.Services.Count} 件、キャラクター {_appData.Characters.Count} 件）";
        }
    }

    /// <summary>%USERPROFILE%\AppData\LocalLow（Application.persistentDataPath の 2 つ上）。</summary>
    private static string GetLocalLowPath()
    {
        string own = Application.persistentDataPath;
        string companyFolder = string.IsNullOrEmpty(own) ? null : Path.GetDirectoryName(own);
        string localLow = string.IsNullOrEmpty(companyFolder) ? null : Path.GetDirectoryName(companyFolder);
        if (!string.IsNullOrEmpty(localLow)) return localLow;

        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(profile, "AppData", "LocalLow");
    }

    private void OnChooseAppDataFolderClicked()
    {
        string selected = EditorUtility.OpenFolderPanel("DesktopAgent のデータフォルダを選ぶ（Settings と Characters があるフォルダ）",
            _appDataFolder ?? GetLocalLowPath(), string.Empty);
        if (string.IsNullOrEmpty(selected)) return;

        if (!File.Exists(Path.Combine(selected, DesktopAgentDataLayout.SettingsRelativePath)))
        {
            if (!EditorUtility.DisplayDialog("DesktopAgent のデータ",
                $"選んだフォルダに {DesktopAgentDataLayout.SettingsRelativePath} がありません。このフォルダを使いますか？",
                "使う", "やめる"))
            {
                return;
            }
        }

        EditorPrefs.SetString(AppDataFolderPrefKey, selected);
        LoadAppData();
        ApplyValuesToFields();
        Validate();
    }

    /// <summary>
    /// サービスの選択肢を作る。先頭は「指定しない」（空。アプリの既定を使う）。今の値が登録されていなければ「未登録」として残す
    /// （DesktopAgent のデータが見つからない環境で、保存済みの値を消さないため）。
    /// </summary>
    private void ShowServiceChoices(DropdownField field, List<string> ids, string role, string selectedId)
    {
        ids.Clear();
        if (field == null) return;

        var choices = new List<string> { "（指定しない: アプリの既定を使う）" };
        ids.Add(string.Empty);
        foreach (var service in _appData.GetServices(role))
        {
            ids.Add(service.id);
            choices.Add(service.Label);
        }

        string selected = (selectedId ?? string.Empty).Trim();
        int index = ids.FindIndex(id => string.Equals(id, selected, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            ids.Add(selected);
            choices.Add($"{selected}（DesktopAgent に未登録）");
            index = ids.Count - 1;
        }

        field.choices = choices;
        field.SetValueWithoutNotify(choices[index]);
    }

    private static string SelectedServiceId(DropdownField field, List<string> ids)
    {
        int index = field?.index ?? -1;
        return index >= 0 && index < ids.Count ? ids[index] : string.Empty;
    }

    // ─── 以前のエクスポート（CompanionExportCache） ─────────────────────────────────

    private void RefreshCacheList()
    {
        _cacheEntries = CompanionExportCache.LoadAll();
        if (m_CacheField == null) return;

        var choices = _cacheEntries.ConvertAll(e => e.Label);
        if (choices.Count == 0)
        {
            m_CacheField.choices = new List<string> { "（まだありません）" };
            m_CacheField.SetValueWithoutNotify(m_CacheField.choices[0]);
            m_CacheField.SetEnabled(false);
            m_RestoreCacheButton?.SetEnabled(false);
            return;
        }

        m_CacheField.choices = choices;
        m_CacheField.SetEnabled(true);
        m_RestoreCacheButton?.SetEnabled(true);

        // ターゲットの UUID のものがあれば選んでおく
        string uuid = GetTargetDescriptor()?.CharacterUuid;
        int index = string.IsNullOrEmpty(uuid) ? -1 : _cacheEntries.FindIndex(e => e.characterUuid == uuid);
        m_CacheField.SetValueWithoutNotify(choices[Math.Max(0, index)]);
    }

    /// <summary>
    /// 選んだ以前のエクスポートの入力内容を読み込む。UUID は次のエクスポートで使う
    /// （ターゲットが別の UUID を持っていれば、どちらを使うか確かめる）。
    /// </summary>
    private void OnRestoreCacheClicked()
    {
        int index = m_CacheField?.index ?? -1;
        if (index < 0 || index >= _cacheEntries.Count) return;

        var entry = _cacheEntries[index];
        string currentUuid = GetTargetDescriptor()?.CharacterUuid ?? string.Empty;
        bool adoptUuid = true;
        if (!string.IsNullOrEmpty(currentUuid) && currentUuid != entry.characterUuid)
        {
            adoptUuid = EditorUtility.DisplayDialog("キャラクター ID",
                $"ターゲットは別のキャラクター ID（{currentUuid}）を持っています。\n\n"
                + $"読み込んだ ID（{entry.characterUuid}）で出力すると、DesktopAgent ではその ID のキャラクターとして上書きされます。"
                + "今の ID のまま出力すると、入力内容だけを使います。",
                "読み込んだ ID を使う", "今の ID のまま");
        }

        _nameValue = entry.characterName ?? string.Empty;
        _callNameValue = entry.callName ?? string.Empty;
        _personalityValue = entry.personalityPrompt ?? string.Empty;
        _greetingsValue = JoinGreetings(entry.greetings);
        _ttsServiceValue = entry.ttsServiceId ?? string.Empty;
        _ttsSpeakerValue = entry.ttsSpeakerId ?? string.Empty;
        _ttsStyleValue = entry.ttsStyleId;
        _agentServiceValue = entry.agentServiceId ?? string.Empty;
        _wakeWords = entry.wakeWords != null ? entry.wakeWords.FindAll(w => w != null) : new List<WakeWord>();
        if (!string.IsNullOrEmpty(entry.portraitAssetPath))
        {
            var portrait = AssetDatabase.LoadAssetAtPath<Texture2D>(entry.portraitAssetPath);
            if (portrait != null) _portraitTexture = portrait;
        }

        _pendingUuid = adoptUuid ? entry.characterUuid : string.Empty;
        ApplyValuesToFields();
        Validate();
    }

    /// <summary>出力に成功したときの入力内容を保存する。</summary>
    private void SaveExportCache(string characterUuid)
    {
        var entry = new CompanionExportCache.Entry
        {
            characterUuid = characterUuid,
            characterName = m_NameField?.value ?? _nameValue ?? string.Empty,
            callName = m_CallNameField?.value ?? _callNameValue ?? string.Empty,
            personalityPrompt = m_PersonalityField?.value ?? _personalityValue ?? string.Empty,
            portraitAssetPath = _portraitTexture != null ? AssetDatabase.GetAssetPath(_portraitTexture) : string.Empty,
            ttsServiceId = _ttsServiceValue ?? string.Empty,
            ttsSpeakerId = _ttsSpeakerValue ?? string.Empty,
            ttsStyleId = _ttsStyleValue,
            agentServiceId = _agentServiceValue ?? string.Empty,
            wakeWords = _wakeWords.FindAll(w => w != null).ConvertAll(w => new WakeWord(w.language, w.phrase)),
            greetings = ParseGreetings(m_GreetingsField?.value ?? _greetingsValue),
            targetName = _target != null ? _target.name : string.Empty,
            exportedAtUtc = DateTime.UtcNow.ToString("o"),
        };

        if (CompanionExportCache.Save(entry))
        {
            AssetDatabase.ImportAsset(CompanionExportCache.GetPath(characterUuid));
        }

        RefreshCacheList();
    }

    // ─── Target selection ──────────────────────────────────────────────────────

    private void OnTargetChanged(ChangeEvent<UnityEngine.Object> evt)
    {
        _target = evt.newValue as GameObject;
        _pendingUuid = string.Empty;

        CompanionDescripter existing = _target != null ? _target.GetComponent<CompanionDescripter>() : null;
        SetupMissingComponents();

        if (existing != null)
        {
            LoadFieldsFromDescriptor(existing);
        }
        else
        {
            ResetFieldsToDefault();
            if (_target != null)
            {
                _nameValue = _target.name;
                _wakeWords = WakeWord.CreateDefaults(_target.name);
                ApplyValuesToFields();
            }
        }

        RefreshCacheList();
        Validate();
    }

    /// <summary>
    /// ターゲットに足りない設定のコンポーネントを付ける（<see cref="CompanionCharacterSetup"/>）。
    /// プレハブのアセットはプレハブを開いて付けて保存し、シーンのオブジェクトは Undo で付けてシーンを変更ありにする（保存はしない）。
    /// インポートしたモデル（FBX など）のアセットは変えられないので何もしない（エクスポートの検証でシーンに置くよう伝える）
    /// </summary>
    private void SetupMissingComponents()
    {
        if (_target == null) return;

        string assetPath = AssetDatabase.GetAssetPath(_target);
        List<string> added;
        if (string.IsNullOrEmpty(assetPath))
        {
            added = CompanionCharacterSetup.SetupMissing(_target);
            if (added.Count > 0) EditorSceneManager.MarkSceneDirty(_target.scene);
        }
        else
        {
            if (PrefabUtility.GetPrefabAssetType(_target) != PrefabAssetType.Regular
                && PrefabUtility.GetPrefabAssetType(_target) != PrefabAssetType.Variant) return;

            GameObject root = PrefabUtility.LoadPrefabContents(assetPath);
            try
            {
                added = CompanionCharacterSetup.SetupMissing(root);
                if (added.Count > 0) PrefabUtility.SaveAsPrefabAsset(root, assetPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            if (added.Count > 0)
            {
                // 保存で再インポートされたアセットを指し直す
                _target = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                m_TargetField?.SetValueWithoutNotify(_target);
            }
        }

        if (added.Count > 0)
        {
            Debug.Log($"{nameof(CompanionSDK_Exporter)}: 「{_target.name}」に足りないコンポーネントを付けました（{string.Join("・", added)}）。", _target);
        }
    }

    private void LoadFieldsFromDescriptor(CompanionDescripter descriptor)
    {
        var so = new SerializedObject(descriptor);

        _nameValue = so.FindProperty("characterName")?.stringValue ?? string.Empty;
        _callNameValue = so.FindProperty("callName")?.stringValue ?? string.Empty;
        _personalityValue = so.FindProperty("personalityPrompt")?.stringValue ?? string.Empty;

        var greetings = new List<string>();
        var greetingsProp = so.FindProperty("greetings");
        if (greetingsProp != null && greetingsProp.isArray)
        {
            for (int i = 0; i < greetingsProp.arraySize; i++)
            {
                greetings.Add(greetingsProp.GetArrayElementAtIndex(i).stringValue);
            }
        }

        _greetingsValue = JoinGreetings(greetings);

        _wakeWords = new List<WakeWord>();
        var wakeWordsProp = so.FindProperty("wakeWords");
        if (wakeWordsProp != null && wakeWordsProp.isArray)
        {
            for (int i = 0; i < wakeWordsProp.arraySize; i++)
            {
                var element = wakeWordsProp.GetArrayElementAtIndex(i);
                _wakeWords.Add(new WakeWord(
                    element.FindPropertyRelative("language")?.stringValue ?? WakeWord.LanguageJapanese,
                    element.FindPropertyRelative("phrase")?.stringValue ?? string.Empty));
            }
        }

        var ttsProp = so.FindProperty("ttsProfile");
        if (ttsProp != null)
        {
            var engineProp = ttsProp.FindPropertyRelative("engine");
            _ttsEngineValue = engineProp != null
                ? (CompanionDescripter.TtsEngine)engineProp.enumValueIndex
                : CompanionDescripter.TtsEngine.Coeiroink;
            _ttsServiceValue = ttsProp.FindPropertyRelative("serviceId")?.stringValue ?? string.Empty;
            _ttsSpeakerValue = ttsProp.FindPropertyRelative("speakerId")?.stringValue ?? string.Empty;
            _ttsStyleValue = ttsProp.FindPropertyRelative("styleId")?.intValue ?? 0;
        }
        else
        {
            _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
            _ttsServiceValue = string.Empty;
            _ttsSpeakerValue = string.Empty;
            _ttsStyleValue = 0;
        }

        _agentServiceValue = so.FindProperty("agentServiceId")?.stringValue ?? string.Empty;
        _portraitTexture = so.FindProperty("portrait")?.objectReferenceValue as Texture2D;

        ApplyValuesToFields();
    }

    private void ResetFieldsToDefault()
    {
        _nameValue = string.Empty;
        _callNameValue = string.Empty;
        _wakeWords = new List<WakeWord>();
        _personalityValue = string.Empty;
        _greetingsValue = string.Empty;
        _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
        _ttsServiceValue = string.Empty;
        _ttsSpeakerValue = string.Empty;
        _ttsStyleValue = 0;
        _agentServiceValue = string.Empty;
        _portraitTexture = null;

        ApplyValuesToFields();
    }

    /// <summary>
    /// 保持している入力内容（バッキングフィールド）を、UI の各コントロールへ反映する。
    /// ウィンドウの再生成後の復元、ターゲット変更時のリセット/再読込のいずれからも呼び出される。
    /// </summary>
    private void ApplyValuesToFields()
    {
        m_NameField?.SetValueWithoutNotify(_nameValue);
        m_CallNameField?.SetValueWithoutNotify(_callNameValue);
        RebuildWakeWordList();
        m_PersonalityField?.SetValueWithoutNotify(_personalityValue);
        m_GreetingsField?.SetValueWithoutNotify(_greetingsValue);
        ShowServiceChoices(m_TtsServiceField, _ttsServiceIds, DesktopAgentAppData.RoleTts, _ttsServiceValue);
        m_TtsSpeakerField?.SetValueWithoutNotify(_ttsSpeakerValue);
        m_TtsStyleField?.SetValueWithoutNotify(_ttsStyleValue);
        ShowServiceChoices(m_AgentServiceField, _agentServiceIds, DesktopAgentAppData.RoleAgent, _agentServiceValue);
        UpdatePortraitPreview();
        UpdateUuidLabel();
    }

    private void UpdateUuidLabel()
    {
        if (m_UuidLabel == null) return;
        if (!string.IsNullOrEmpty(_pendingUuid))
        {
            m_UuidLabel.text = $"キャラクター ID（UUID）: {_pendingUuid}（以前のエクスポートから読み込みました。次のエクスポートで保存します）";
            return;
        }

        string uuid = GetTargetDescriptor()?.CharacterUuid;
        m_UuidLabel.text = "キャラクター ID（UUID）: " + (string.IsNullOrEmpty(uuid) ? "未発行（初回のエクスポートで発行します）" : uuid);
    }

    private CompanionDescripter GetTargetDescriptor()
    {
        return _target != null ? _target.GetComponent<CompanionDescripter>() : null;
    }

    private void UpdatePortraitPreview()
    {
        if (m_PortraitImage == null) return;
        m_PortraitImage.image = _portraitTexture;
    }

    // ─── Greetings ─────────────────────────────────────────────────────────────

    /// <summary>あいさつの入力（1 行に 1 つ）を一覧にする。前後の空白を除き、空の行と重複を飛ばす。</summary>
    private static List<string> ParseGreetings(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text)) return result;

        foreach (string line in text.Split('\n'))
        {
            string greeting = line.Trim();
            if (greeting.Length > 0 && !result.Contains(greeting)) result.Add(greeting);
        }

        return result;
    }

    private static string JoinGreetings(List<string> greetings)
    {
        return greetings == null ? string.Empty : string.Join("\n", greetings.FindAll(g => !string.IsNullOrWhiteSpace(g)));
    }

    // ─── Wake words ────────────────────────────────────────────────────────────

    private static readonly List<string> WakeWordLanguages = new List<string> { WakeWord.LanguageJapanese, WakeWord.LanguageEnglish };

    private void OnAddWakeWordClicked()
    {
        string baseName = string.IsNullOrWhiteSpace(_callNameValue) ? _nameValue : _callNameValue;
        _wakeWords.Add(new WakeWord(WakeWord.GuessLanguage(baseName), string.Empty));
        RebuildWakeWordList();
        Validate();
    }

    /// <summary>
    /// 起動ワードの入力行（言語・語句・認識プレビュー・削除ボタン）を作り直す。
    /// 語句の入力中は行を作り直さず、プレビューのみ更新する（フォーカスを維持するため）。
    /// </summary>
    private void RebuildWakeWordList()
    {
        if (m_WakeWordList == null) return;
        m_WakeWordList.Clear();

        for (int i = 0; i < _wakeWords.Count; i++)
        {
            int index = i;
            var wakeWord = _wakeWords[index] ?? new WakeWord();
            _wakeWords[index] = wakeWord;

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 2;

            var languageField = new DropdownField(WakeWordLanguages,
                WakeWordLanguages.Contains(wakeWord.language) ? wakeWord.language : WakeWord.LanguageJapanese);
            languageField.style.width = 60;
            languageField.style.flexShrink = 0;

            var phraseField = new TextField { value = wakeWord.phrase ?? string.Empty };
            phraseField.style.flexGrow = 1;
            phraseField.style.flexShrink = 1;
            phraseField.style.flexBasis = 0;
            phraseField.style.minWidth = 80;

            // ウィンドウ幅に合わせて縮み、収まらない場合は折り返す
            var previewLabel = new Label();
            previewLabel.style.flexGrow = 1;
            previewLabel.style.flexShrink = 1;
            previewLabel.style.flexBasis = 0;
            previewLabel.style.minWidth = 0;
            previewLabel.style.marginLeft = 6;
            previewLabel.style.whiteSpace = WhiteSpace.Normal;

            var removeButton = new Button(() =>
            {
                _wakeWords.RemoveAt(index);
                RebuildWakeWordList();
                Validate();
            }) { text = "×" };
            removeButton.style.flexShrink = 0;

            languageField.RegisterValueChangedCallback(evt =>
            {
                wakeWord.language = evt.newValue;
                UpdateWakeWordPreview(previewLabel, wakeWord);
                Validate();
            });
            phraseField.RegisterValueChangedCallback(evt =>
            {
                wakeWord.phrase = evt.newValue;
                UpdateWakeWordPreview(previewLabel, wakeWord);
                Validate();
            });

            row.Add(languageField);
            row.Add(phraseField);
            row.Add(previewLabel);
            row.Add(removeButton);
            m_WakeWordList.Add(row);

            UpdateWakeWordPreview(previewLabel, wakeWord);
        }
    }

    private static void UpdateWakeWordPreview(Label label, WakeWord wakeWord)
    {
        var result = WakeWordValidator.Validate(wakeWord);
        label.text = result.Preview;
        label.tooltip = result.Message ?? string.Empty;
        label.style.color = result.Severity switch
        {
            WakeWordValidator.Severity.Error => new Color(0.9f, 0.3f, 0.3f),
            WakeWordValidator.Severity.Warning => new Color(0.9f, 0.75f, 0.2f),
            _ => new StyleColor(StyleKeyword.Null),
        };
    }

    /// <summary>
    /// 出力時に使用する呼び名（未入力なら名前）。
    /// </summary>
    private string GetEffectiveCallName()
    {
        string callName = m_CallNameField?.value ?? _callNameValue;
        return string.IsNullOrWhiteSpace(callName) ? (m_NameField?.value ?? _nameValue ?? string.Empty) : callName.Trim();
    }

    /// <summary>
    /// 出力する起動ワード。空欄の行は除外し、1つもない場合は呼び名から既定値を生成する。
    /// </summary>
    private List<WakeWord> BuildExportWakeWords(out bool isGenerated)
    {
        var result = new List<WakeWord>();
        var seen = new HashSet<string>();
        foreach (var wakeWord in _wakeWords)
        {
            if (wakeWord == null || string.IsNullOrWhiteSpace(wakeWord.phrase)) continue;

            string language = string.IsNullOrWhiteSpace(wakeWord.language) ? WakeWord.LanguageJapanese : wakeWord.language;
            string phrase = wakeWord.phrase.Trim();
            if (!seen.Add($"{language}\n{WakeWordVocabulary.ToGrammarKey(phrase)}")) continue;

            result.Add(new WakeWord(language, phrase));
        }

        isGenerated = result.Count == 0;
        if (isGenerated)
        {
            result.AddRange(WakeWord.CreateDefaults(GetEffectiveCallName()));
        }

        return result;
    }

    private void ValidateWakeWords(List<ErrorContent> errors, ref bool hasCritical)
    {
        var wakeWords = BuildExportWakeWords(out bool isGenerated);
        if (wakeWords.Count == 0)
        {
            errors.Add(new ErrorContent("起動ワードがありません（音声で呼び出せません）", ErrorLevel.Warning));
            return;
        }

        if (isGenerated)
        {
            errors.Add(new ErrorContent($"起動ワードが未設定のため、呼び名「{wakeWords[0].phrase}」（{wakeWords[0].language}）を使用します", ErrorLevel.Warning));
        }

        int usableCount = 0;
        foreach (var wakeWord in wakeWords)
        {
            var result = WakeWordValidator.Validate(wakeWord);
            if (result.Severity != WakeWordValidator.Severity.Error) usableCount++;
            if (result.Message == null) continue;

            // 自動生成した起動ワードは利用者が入力したものではないため、出力を止めない
            bool isCritical = result.Severity == WakeWordValidator.Severity.Error && !isGenerated;
            errors.Add(new ErrorContent(result.Message, isCritical ? ErrorLevel.Critical : ErrorLevel.Warning));
            hasCritical |= isCritical;
        }

        if (usableCount == 0 && isGenerated)
        {
            errors.Add(new ErrorContent("音声で呼び出せる起動ワードがありません。起動ワードを追加してください", ErrorLevel.Warning));
        }
    }

    // ─── Portrait: capture from scene camera ──────────────────────────────────

    private void OnCapturePortraitClicked()
    {
        Camera camera = FindSceneMainCamera();
        if (camera == null)
        {
            Validate();
            AddErrorLog(new ErrorContent("シーンにメインカメラが見つかりません。ポートレート撮影用のカメラをシーンに配置してください。", ErrorLevel.Critical));
            return;
        }

        RenderTexture rt = new RenderTexture(PortraitCaptureSize, PortraitCaptureSize, 24);
        RenderTexture previousTarget = camera.targetTexture;
        RenderTexture previousActive = RenderTexture.active;
        Texture2D capturedTex = null;
        try
        {
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;

            capturedTex = new Texture2D(PortraitCaptureSize, PortraitCaptureSize, TextureFormat.RGBA32, false);
            capturedTex.ReadPixels(new Rect(0, 0, PortraitCaptureSize, PortraitCaptureSize), 0, 0);
            capturedTex.Apply();
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        // 短辺基準で正方形にクロップし、最終的なポートレートサイズへリサイズする
        Texture2D finalTex = CropToSquareAndResize(capturedTex, PortraitFinalSize);
        UnityEngine.Object.DestroyImmediate(capturedTex);

        if (finalTex == null)
        {
            AddErrorLog(new ErrorContent("キャプチャした画像の処理に失敗しました。", ErrorLevel.Critical));
            return;
        }

        string baseName = SanitizeFileName(!string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : (_target != null ? _target.name : "character"));
        string assetPath = $"{GeneratedAssetsFolder}/{baseName}_portrait.png";

        Directory.CreateDirectory(GeneratedAssetsFolder);
        File.WriteAllBytes(assetPath, finalTex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(finalTex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        EnsureTextureReadable(assetPath);
        _portraitTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        UpdatePortraitPreview();
        Validate();
    }

    // ─── Portrait: load from file ──────────────────────────────────────────────

    private void OnLoadPortraitFromFileClicked()
    {
        string sourcePath = EditorUtility.OpenFilePanel("ポートレート画像を選択", "", "png,jpg,jpeg");
        if (string.IsNullOrEmpty(sourcePath)) return;

        byte[] rawBytes;
        try
        {
            rawBytes = File.ReadAllBytes(sourcePath);
        }
        catch (Exception ex)
        {
            AddErrorLog(new ErrorContent($"画像の読み込みに失敗しました: {sourcePath}\n{ex.Message}", ErrorLevel.Critical));
            return;
        }

        var loadedTex = new Texture2D(2, 2);
        bool decoded = loadedTex.LoadImage(rawBytes);
        if (!decoded)
        {
            UnityEngine.Object.DestroyImmediate(loadedTex);
            AddErrorLog(new ErrorContent($"画像のデコードに失敗しました: {sourcePath}", ErrorLevel.Critical));
            return;
        }

        // 短辺基準で正方形にクロップし、最終的なポートレートサイズへリサイズする
        Texture2D finalTex = CropToSquareAndResize(loadedTex, PortraitFinalSize);
        UnityEngine.Object.DestroyImmediate(loadedTex);

        if (finalTex == null)
        {
            AddErrorLog(new ErrorContent($"画像の処理に失敗しました: {sourcePath}", ErrorLevel.Critical));
            return;
        }

        string baseName = SanitizeFileName(!string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : (_target != null ? _target.name : "character"));
        string assetPath = $"{GeneratedAssetsFolder}/{baseName}_portrait.png";

        Directory.CreateDirectory(GeneratedAssetsFolder);
        File.WriteAllBytes(assetPath, finalTex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(finalTex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        EnsureTextureReadable(assetPath);
        _portraitTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (_portraitTexture == null)
        {
            AddErrorLog(new ErrorContent($"画像の読み込みに失敗しました: {sourcePath}", ErrorLevel.Critical));
        }
        UpdatePortraitPreview();
        Validate();
    }

    /// <summary>
    /// テクスチャの短辺を基準に中央から正方形を切り出し、指定サイズへリサイズする。
    /// </summary>
    private static Texture2D CropToSquareAndResize(Texture2D source, int targetSize)
    {
        if (source == null) return null;

        int shortSide = Mathf.Min(source.width, source.height);
        if (shortSide <= 0) return null;

        float cropX = (source.width - shortSide) * 0.5f;
        float cropY = (source.height - shortSide) * 0.5f;

        // Graphics.Blit の UV スケール・オフセットとして、中央の正方形領域のみをサンプリングする
        Vector2 uvScale = new Vector2((float)shortSide / source.width, (float)shortSide / source.height);
        Vector2 uvOffset = new Vector2(cropX / source.width, cropY / source.height);

        RenderTexture rt = RenderTexture.GetTemporary(targetSize, targetSize, 0, RenderTextureFormat.ARGB32);
        RenderTexture previousActive = RenderTexture.active;
        Texture2D result = null;
        try
        {
            Graphics.Blit(source, rt, uvScale, uvOffset);
            RenderTexture.active = rt;

            result = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false);
            result.ReadPixels(new Rect(0, 0, targetSize, targetSize), 0, 0);
            result.Apply();
        }
        finally
        {
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
        }

        return result;
    }

    private static Camera FindSceneMainCamera()
    {
        Camera main = Camera.main;
        if (main != null) return main;

        var cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
        foreach (var cam in cameras)
        {
            if (cam != null && cam.gameObject.scene.IsValid() && cam.isActiveAndEnabled) return cam;
        }
        return null;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "character";
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        return name;
    }

    /// <summary>
    /// インポートされたテクスチャアセットを Read/Write 可能かつ非圧縮フォーマットにする。
    /// Unity のデフォルトのテクスチャインポート設定では Read/Write が無効化されているほか、
    /// プラットフォーム用の圧縮フォーマット（DXT 等）が適用される。<c>Texture2D.EncodeToPNG</c> は
    /// 圧縮フォーマットのテクスチャを直接サポートしないため、ポートレート画像として確実に
    /// 利用できるよう、ここで明示的に Read/Write と非圧縮を有効化する。
    /// </summary>
    private static void EnsureTextureReadable(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return;

        bool changed = false;
        if (!importer.isReadable)
        {
            importer.isReadable = true;
            changed = true;
        }

        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
        {
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            changed = true;
        }

        if (changed)
        {
            importer.SaveAndReimport();
        }
    }

    /// <summary>
    /// テクスチャを PNG バイト列へエンコードする。<c>Texture2D.EncodeToPNG</c> は圧縮フォーマット
    /// （DXT 等）のテクスチャを直接サポートしておらず、圧縮テクスチャに対して呼び出すと
    /// "Unsupported texture format" エラーをログ出力したうえで null を返す。
    /// このメソッドは、テクスチャの元のフォーマットや Read/Write 設定に関わらず安全に
    /// エンコードできるよう、GPU 経由（RenderTexture への Blit + ReadPixels）で
    /// 非圧縮フォーマット（RGBA32）へ一度コピーしてからエンコードする。
    /// 既存のアセットに対して直接 <c>CompanionDescripter.portrait</c> を割り当てた場合など、
    /// <see cref="EnsureTextureReadable"/> を経由していないテクスチャに対する保険としても機能する。
    /// </summary>
    private static byte[] EncodeTextureToPngSafe(Texture2D source)
    {
        if (source == null) return null;

        var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previousActive = RenderTexture.active;
        Texture2D uncompressedCopy = null;
        try
        {
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;

            uncompressedCopy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            uncompressedCopy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            uncompressedCopy.Apply();

            return uncompressedCopy.EncodeToPNG();
        }
        finally
        {
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
            if (uncompressedCopy != null) UnityEngine.Object.DestroyImmediate(uncompressedCopy);
        }
    }

    /// <summary>
    /// ルート配下（自身含む）に Missing Script（スクリプト参照が解決できないコンポーネント）が
    /// 存在するかどうかを判定する。存在する場合はプレハブとして保存できないため、事前に検出する。
    /// GetComponentsInChildren&lt;Component&gt;() は Missing Script を含むかどうかが不安定なため、
    /// Unity 公式の GameObjectUtility.GetMonoBehavioursWithMissingScriptCount を各 GameObject に対して使用する。
    /// </summary>
    private static bool HasMissingScripts(GameObject root)
    {
        if (root == null) return false;

        var transforms = root.GetComponentsInChildren<Transform>(true);
        foreach (var t in transforms)
        {
            if (t == null) continue;
            if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject) > 0) return true;
        }
        return false;
    }

    // ─── Validation ─────────────────────────────────────────────────────────────

    private void Validate()
    {
        if (m_ErrorListContainer == null) return;
        m_ErrorListContainer.Clear();

        bool hasCritical = false;
        var errors = new List<ErrorContent>();

        string unityWarning = GetUnityVersionMismatchMessage();
        if (unityWarning != null)
        {
            errors.Add(new ErrorContent(unityWarning, ErrorLevel.Warning));
        }

        if (_target == null)
        {
            errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.CharNoCompanionData}] キャラクターのルートオブジェクト（Target Model）が指定されていません", ErrorLevel.Critical));
            hasCritical = true;
        }
        else
        {
            if (_target.GetComponent<Animator>() == null)
            {
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.CharNoAnimator}] ルートオブジェクトに Animator がアタッチされていません", ErrorLevel.Critical));
                hasCritical = true;
            }

            if (!IsValidRootPivot(_target.transform))
            {
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.CharInvalidPivot}] ルートオブジェクトのスケールに 0 以下の値があるか、位置・回転・スケールが数値ではありません", ErrorLevel.Critical));
                hasCritical = true;
            }

            if (HasMissingScripts(_target))
            {
                errors.Add(new ErrorContent("ヒエラルキー内に Missing Script（見つからないスクリプト）のコンポーネントがあります。プレハブとして保存できないため、該当コンポーネントを削除してください。", ErrorLevel.Critical));
                hasCritical = true;
            }

            //設定のコンポーネントの参照と、バンドルに残せないスクリプト（spec/sdk.md §2.6）
            var characterIssues = new List<CharacterPackageIssue>();
            CompanionAuthoring.WriteAll(_target, new CompanionCharacterData(), characterIssues);
            CompanionScriptPolicy.CollectUnsupported(_target, characterIssues);
            foreach (var issue in characterIssues)
            {
                errors.Add(new ErrorContent(DescribeCharacterIssue(issue), issue.isError ? ErrorLevel.Critical : ErrorLevel.Warning));
                if (issue.isError) hasCritical = true;
            }

            if (FindDuplicateUuidOwner() is CompanionDescripter duplicate)
            {
                errors.Add(new ErrorContent($"「{duplicate.gameObject.name}」も同じキャラクター ID を持っています（複製した場合など）。エクスポート時に新しい ID を発行するか選べます", ErrorLevel.Warning));
            }

            if (string.IsNullOrWhiteSpace(m_NameField?.value))
                errors.Add(new ErrorContent("名前が未入力です（GameObject 名で代用されます）", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(m_CallNameField?.value))
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnNoCallName}] 呼び名が未入力です（名前を使います）", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(m_PersonalityField?.value))
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnNoPersonality}] 性格設定プロンプトが未入力です", ErrorLevel.Warning));

            if (ParseGreetings(m_GreetingsField?.value ?? _greetingsValue).Count == 0)
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnNoGreetings}] 出現時のあいさつが未入力です（アプリの既定のあいさつを使います）", ErrorLevel.Warning));

            if (_portraitTexture == null)
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnNoPortrait}] ポートレート画像が未設定です", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(_ttsServiceValue))
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnTtsUnset}] TTS（サービス）が未選択です（アプリの割り当て・既定の TTS を使います）", ErrorLevel.Warning));
            else if (_appDataFolder != null && _appData.FindService(_ttsServiceValue, DesktopAgentAppData.RoleTts) == null)
                errors.Add(new ErrorContent($"TTS のサービス「{_ttsServiceValue}」はこの PC の DesktopAgent に登録されていません（登録されていないアプリでは、アプリの既定の TTS を使います）", ErrorLevel.Warning));

            if (!string.IsNullOrWhiteSpace(_ttsServiceValue) && string.IsNullOrWhiteSpace(m_TtsSpeakerField?.value))
                errors.Add(new ErrorContent("TTS の話者ID (speakerId) が未入力です（エンジンの既定の話者を使います）", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(_agentServiceValue))
                errors.Add(new ErrorContent($"[{CharacterPackageErrorCodes.WarnAgentUnset}] エージェント（サービス）が未選択です（アプリの割り当て・既定のエージェントを使います）", ErrorLevel.Warning));
            else if (_appDataFolder != null && _appData.FindService(_agentServiceValue, DesktopAgentAppData.RoleAgent) == null)
                errors.Add(new ErrorContent($"エージェントのサービス「{_agentServiceValue}」はこの PC の DesktopAgent に登録されていません（登録されていないアプリでは、アプリの既定のエージェントを使います）", ErrorLevel.Warning));

            ValidateWakeWords(errors, ref hasCritical);
        }

        if (errors.Count == 0)
        {
            errors.Add(new ErrorContent("検証に問題はありません", ErrorLevel.Safe));
        }

        foreach (var error in errors) AddErrorLog(error);

        _lastValidationHasCritical = hasCritical;
        if (m_ExportButton != null) m_ExportButton.SetEnabled(!hasCritical);
    }

    void AddErrorLog(ErrorContent error){
        if (m_ErrorListContainer == null || m_ErrorItem == null) return;

        VisualElement newErrorItem = m_ErrorItem.Instantiate();

        Image levelImage = newErrorItem.Q<Image>("error-level");
        Label messageLabel = newErrorItem.Q<Label>("error-message");

        if(messageLabel != null){
            messageLabel.text = error.message;
        }

        if(levelImage  != null){
            switch (error.level)
            {
                case ErrorLevel.Safe:
                    levelImage.tintColor = Color.green;
                    break;
                case ErrorLevel.Warning:
                    levelImage.tintColor = Color.yellow;
                    break;
                case ErrorLevel.Critical:
                    levelImage.tintColor = Color.red;
                    break;
                default:
                    levelImage.tintColor = Color.white;
                    break;
            }
        }
        
        m_ErrorListContainer.Add(newErrorItem);
    }

    // ─── Export ─────────────────────────────────────────────────────────────────

    private void OnExportClicked()
    {
        Validate();
        if (_lastValidationHasCritical)
        {
            EditorUtility.DisplayDialog("エクスポート不可", "致命的なエラーがあるため出力できません。エラー一覧を確認してください。", "OK");
            return;
        }

        // UUID の発行と入力内容の書き戻しは、スナップショットより前に行う（記述子はスナップショットから取り除かれる）
        string characterUuid = EnsureCharacterUuidAndSaveFields(out string uuidError);
        if (characterUuid == null)
        {
            if (uuidError != null) EditorUtility.DisplayDialog("エクスポート不可", uuidError, "OK");
            return;
        }

        if (!ConfirmOverwriteInApp(characterUuid)) return;

        string assetPath = ResolveOrSnapshotPrefabAssetPath(_target, out string resolveError, out bool isTemporarySnapshot);
        if (string.IsNullOrEmpty(assetPath))
        {
            EditorUtility.DisplayDialog("エクスポート不可", resolveError ?? "ターゲットのプレハブアセットを特定できませんでした。", "OK");
            return;
        }

        string companionDataAssetPath = null;
        string mergedControllerPath = null;
        var mergeIssues = new List<CharacterPackageIssue>();

        try
        {
            if (!IsHierarchyPreserved(_target, assetPath))
            {
                EditorUtility.DisplayDialog("エクスポート不可",
                    $"[{CharacterPackageErrorCodes.CharHierarchyNotPreserved}] プレハブにしたときに親子関係（オブジェクトの数）が変わりました。Console を確認してください。", "OK");
                return;
            }

            if (!MergeAnimatorControllerIntoPrefab(assetPath, out mergedControllerPath, mergeIssues))
            {
                EditorUtility.DisplayDialog("エクスポート失敗", "アニメーターのコントローラーのマージに失敗しました。Console を確認してください。", "OK");
                return;
            }

            var mergeErrors = mergeIssues.FindAll(i => i.isError);
            if (mergeErrors.Count > 0)
            {
                EditorUtility.DisplayDialog("エクスポート不可",
                    "アニメーションの設定に問題があるため出力できません:\n" + string.Join("\n", mergeErrors.ConvertAll(DescribeAnimationIssue)), "OK");
                return;
            }

            var characterIssues = new List<CharacterPackageIssue>();
            if (!WriteCompanionDataAndStripAuthoring(assetPath, characterIssues, out companionDataAssetPath))
            {
                var characterErrors = characterIssues.FindAll(i => i.isError);
                EditorUtility.DisplayDialog(characterErrors.Count > 0 ? "エクスポート不可" : "エクスポート失敗",
                    characterErrors.Count > 0
                        ? "キャラクターに問題があるため出力できません:\n" + string.Join("\n", characterErrors.ConvertAll(DescribeCharacterIssue))
                        : "キャラクターデータ（companion_data）の書き出しに失敗しました。", "OK");
                return;
            }
            mergeIssues.AddRange(characterIssues);

            // DesktopAgent 側で Missing Script が発生した際に原因を特定できるよう、
            // エクスポート対象ヒエラルキー内の全カスタムスクリプトの GUID を Console に出力する
            LogAllCustomScriptGuids(assetPath);

            string tempDir = Path.Combine(Path.GetTempPath(), "CompanionSDK_Export_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // 依存しているマテリアル・シェーダー・テクスチャ等を確実に単一バンドルへ同梱するため、
                // 依存アセットに付与されている可能性のあるレガシーな AssetBundle 名を一時的にクリアする
                var dependencyPaths = CollectDependencyAssetPaths(assetPath);
                dependencyPaths.Add(companionDataAssetPath);
                var restoreBundleNames = ClearLegacyAssetBundleNames(dependencyPaths);

                AssetBundleManifest manifest;
                try
                {
                    // プレハブのアセット名は Unity の既定（拡張子付きのフルパス）のままにする
                    // （DesktopAgent 側の ReadMetaFromBundleAsync が ".prefab" で終わる名前を
                    // 前提に検索しているため、ここを変更すると検出できなくなる）。
                    // companion_data のみ、固定名 CompanionDataAssetName に正規化する
                    // （DesktopAgent 側が固定名で直接ロードできるようにするため）。
                    var build = new AssetBundleBuild
                    {
                        assetBundleName = ExportedBundleFileName,
                        assetNames = new[] { assetPath, companionDataAssetPath },
                        addressableNames = new[] { string.Empty, CompanionDataAssetName },
                    };

                    manifest = BuildPipeline.BuildAssetBundles(
                        tempDir,
                        new[] { build },
                        BuildAssetBundleOptions.None,
                        BuildTarget.StandaloneWindows64);
                }
                finally
                {
                    RestoreLegacyAssetBundleNames(restoreBundleNames);
                }

                if (manifest == null)
                {
                    EditorUtility.DisplayDialog("エクスポート失敗", "AssetBundle のビルドに失敗しました。Console を確認してください。", "OK");
                    return;
                }

                string builtBundlePath = Path.Combine(tempDir, ExportedBundleFileName);
                if (!File.Exists(builtBundlePath))
                {
                    EditorUtility.DisplayDialog("エクスポート失敗", "ビルド後のバンドルファイルが見つかりません。", "OK");
                    return;
                }

                // ビルド後のバンドルに実際に含まれるアセット名を Console に出力する（companion_data が
                // 正しく同梱されているかを直接確認できるようにするための診断ログ）
                LogBuiltBundleContents(builtBundlePath);

                // マテリアル・シェーダー・テクスチャが実際に同梱されているかを検証する
                var bundleIssues = VerifyBundleAssets(builtBundlePath);
                var bundleErrors = bundleIssues.FindAll(i => i.level == ErrorLevel.Critical).ConvertAll(i => i.message);
                var bundleWarnings = bundleIssues.FindAll(i => i.level != ErrorLevel.Critical).ConvertAll(i => i.message);
                if (bundleErrors.Count > 0)
                {
                    EditorUtility.DisplayDialog("エクスポート不可",
                        "AssetBundle の内容に問題があるため出力できません:\n" + string.Join("\n", bundleErrors), "OK");
                    return;
                }

                var packageFiles = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>(CharacterPackage.BundleFileName, builtBundlePath),
                };
                byte[] portraitPng = _portraitTexture != null ? EncodeTextureToPngSafe(_portraitTexture) : null;
                if (portraitPng != null)
                {
                    string portraitPath = Path.Combine(tempDir, CharacterPackage.PortraitFileName);
                    File.WriteAllBytes(portraitPath, portraitPng);
                    packageFiles.Add(new KeyValuePair<string, string>(CharacterPackage.PortraitFileName, portraitPath));
                }

                var packageManifest = BuildManifest(characterUuid, Path.GetFileNameWithoutExtension(assetPath));

                string defaultFileName = SanitizeFileName(
                    !string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : (_target != null ? _target.name : "character"));

                string savePath = EditorUtility.SaveFilePanel(
                    "キャラクターのパッケージを出力",
                    "",
                    defaultFileName,
                    CharacterPackage.FileExtension.TrimStart('.'));

                if (string.IsNullOrEmpty(savePath)) return;

                CharacterPackageArchive.Write(savePath, packageManifest, packageFiles);

                // 書き出したものをアプリと同じ手順で検証する（互換はアプリの環境でしか判定できないので省く）
                var inspection = CharacterPackageArchive.Inspect(savePath, null);
                if (!inspection.Succeeded)
                {
                    EditorUtility.DisplayDialog("エクスポート失敗",
                        "出力したパッケージの検証に失敗しました:\n" + string.Join("\n", inspection.Issues), "OK");
                    return;
                }

                SaveExportCache(characterUuid);

                string resultMessage = $"キャラクターのパッケージを出力しました:\n{savePath}\n\n" +
                    $"キャラクター ID: {characterUuid}\n\n" +
                    "DesktopAgent の設定画面のキャラクターのページにある「キャラクターを追加」から読み込んでください。";

                bundleWarnings.AddRange(mergeIssues.ConvertAll(DescribeCharacterIssue));
                if (bundleWarnings.Count > 0)
                {
                    resultMessage += "\n\n⚠ 次の点を確認してください:\n" + string.Join("\n", bundleWarnings);
                }

                EditorUtility.DisplayDialog("エクスポート完了", resultMessage, "OK");
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { /* 一時フォルダの削除失敗は無視する */ }
            }
        }
        finally
        {
            // シーンの現在状態から生成した一時スナップショットプレハブは、ビルド後に片付ける
            if (isTemporarySnapshot)
            {
                AssetDatabase.DeleteAsset(assetPath);
            }

            // companion_data.json は毎回最新の入力内容から再生成されるため、ビルド後は常に片付ける
            if (!string.IsNullOrEmpty(companionDataAssetPath))
            {
                AssetDatabase.DeleteAsset(companionDataAssetPath);
            }

            // マージしたコントローラーも毎回作り直すので片付ける
            if (!string.IsNullOrEmpty(mergedControllerPath))
            {
                AssetDatabase.DeleteAsset(mergedControllerPath);
            }
        }
    }

    /// <summary>
    /// ターゲットからビルド対象のプレハブアセットパスを解決する。返すのは常にビルド専用の一時プレハブで、
    /// 以降の処理（CompanionDescripter の除去など）で元のアセットやシーン上のオブジェクトを変更しない。
    /// ・プロジェクトのプレハブアセット（Model Prefab を除く）を直接指定した場合は、一時フォルダへ複製する
    ///   （元アセットを直接書き換えると、CompanionDescripter が失われるうえ、Inspector で表示中の
    ///   オブジェクトが再インポートで破棄され MissingReferenceException の原因になるため）。
    /// ・ヒエラルキー上のオブジェクトの場合は、プレハブ化されているかどうかを問わず、
    ///   シーンで見た目や機能を調整した「現在の状態」をそのまま新規の一時プレハブとしてスナップショットする
    ///   （既存のプレハブアセットへの Apply は行わないため、Model Prefab のインスタンスでも安全に扱える）。
    /// </summary>
    private string ResolveOrSnapshotPrefabAssetPath(GameObject target, out string errorMessage, out bool isTemporarySnapshot)
    {
        errorMessage = null;
        isTemporarySnapshot = false;
        if (target == null) return null;

        // プロジェクトのプレハブアセットを直接指定している場合は、一時プレハブとして複製して使用する
        string directAssetPath = AssetDatabase.GetAssetPath(target);
        if (!string.IsNullOrEmpty(directAssetPath))
        {
            if (PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model)
            {
                errorMessage = "指定されたアセットはインポートされたモデル(Model Prefab)です。シーンに配置し、見た目や機能を調整したうえで Target Model に指定してください。";
                return null;
            }

            string copyPath = GenerateSnapshotAssetPath(target.name);
            if (!AssetDatabase.CopyAsset(directAssetPath, copyPath))
            {
                errorMessage = $"プレハブの複製に失敗しました: {directAssetPath}";
                return null;
            }

            isTemporarySnapshot = true;
            return copyPath;
        }

        if (!target.scene.IsValid())
        {
            errorMessage = "ターゲットがプロジェクト内のプレハブアセットでもシーン上のオブジェクトでもありません。";
            return null;
        }

        // シーン上のオブジェクトは、プレハブ化されているかどうかを問わず、
        // 現在の状態をそのまま一時プレハブとしてスナップショットする
        string snapshotPath = CreateSnapshotPrefab(target, out errorMessage);
        if (string.IsNullOrEmpty(snapshotPath)) return null;

        isTemporarySnapshot = true;
        return snapshotPath;
    }

    /// <summary>
    /// シーン上のオブジェクトの現在の状態（見た目・調整済みの設定を含む）を、
    /// ビルド専用の一時プレハブアセットとしてスナップショットする。
    /// 元のシーン上のオブジェクトやその接続先の既存プレハブアセットは変更しない。
    /// </summary>
    private string CreateSnapshotPrefab(GameObject target, out string errorMessage)
    {
        errorMessage = null;

        string assetPath = GenerateSnapshotAssetPath(target.name);

        GameObject savedPrefab;
        try
        {
            savedPrefab = PrefabUtility.SaveAsPrefabAsset(target, assetPath, out bool success);
            if (!success) savedPrefab = null;
        }
        catch (Exception ex)
        {
            errorMessage = $"現在の状態のスナップショット作成に失敗しました。\n{ex.Message}";
            return null;
        }

        AssetDatabase.Refresh();

        if (savedPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(assetPath) == null)
        {
            errorMessage = $"現在の状態のスナップショット作成に失敗しました: {assetPath}";
            return null;
        }

        return assetPath;
    }

    /// <summary>
    /// ビルド専用の一時プレハブの保存先パスを生成する（フォルダがなければ作成する）。
    /// </summary>
    private string GenerateSnapshotAssetPath(string fallbackName)
    {
        const string snapshotDir = "Assets/CompanionSDKGenerated/ExportSnapshots";
        Directory.CreateDirectory(snapshotDir);
        AssetDatabase.Refresh();

        string baseName = SanitizeFileName(!string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : fallbackName);
        return AssetDatabase.GenerateUniqueAssetPath($"{snapshotDir}/{baseName}.prefab");
    }

    /// <summary>
    /// 指定したプレハブアセットが依存している全アセット（マテリアル・シェーダー・テクスチャ等）の
    /// パス一覧を収集する。Assets/ または Packages/ 配下のプロジェクトアセットのみを対象とする。
    /// </summary>
    private static List<string> CollectDependencyAssetPaths(string rootAssetPath)
    {
        var result = new List<string>();
        var rootAsset = AssetDatabase.LoadAssetAtPath<GameObject>(rootAssetPath);
        if (rootAsset == null) return result;

        var dependencies = EditorUtility.CollectDependencies(new UnityEngine.Object[] { rootAsset });
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dependency in dependencies)
        {
            if (dependency == null) continue;

            string path = AssetDatabase.GetAssetPath(dependency);
            if (string.IsNullOrEmpty(path)) continue;
            if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                && !path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                continue; // 組み込みリソース等は対象外
            }

            if (seenPaths.Add(path)) result.Add(path);
        }

        return result;
    }

    /// <summary>
    /// 依存アセットにレガシーな AssetBundle 名が付与されている場合、単一バンドルへの同梱を妨げるため
    /// 一時的にクリアする。戻り値は復元用の元の値一覧。
    /// </summary>
    private static List<(string path, string name, string variant)> ClearLegacyAssetBundleNames(List<string> assetPaths)
    {
        var original = new List<(string path, string name, string variant)>();

        foreach (var path in assetPaths)
        {
            var importer = AssetImporter.GetAtPath(path);
            if (importer == null || string.IsNullOrEmpty(importer.assetBundleName)) continue;

            original.Add((path, importer.assetBundleName, importer.assetBundleVariant));
            importer.SetAssetBundleNameAndVariant(string.Empty, string.Empty);
        }

        return original;
    }

    /// <summary>
    /// <see cref="ClearLegacyAssetBundleNames"/> でクリアした AssetBundle 名を元に戻す。
    /// </summary>
    private static void RestoreLegacyAssetBundleNames(List<(string path, string name, string variant)> original)
    {
        if (original == null || original.Count == 0) return;

        foreach (var entry in original)
        {
            var importer = AssetImporter.GetAtPath(entry.path);
            importer?.SetAssetBundleNameAndVariant(entry.name, entry.variant);
        }

        AssetDatabase.RemoveUnusedAssetBundleNames();
    }

    /// <summary>
    /// ビルド済みバンドルを一時的にロードし、含まれる全アセット名を Console に出力する。
    /// companion_data（キャラクターデータ JSON）が実際にバンドルへ同梱されているかどうかを
    /// 直接確認できるようにするための診断ログ。
    /// </summary>
    private static void LogBuiltBundleContents(string bundlePath)
    {
        AssetBundle bundle = null;
        try
        {
            bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null)
            {
                Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: ビルド後バンドルの内容確認のための読み込みに失敗しました: {bundlePath}");
                return;
            }

            var assetNames = bundle.GetAllAssetNames();
            Debug.Log($"{nameof(CompanionSDK_Exporter)}: ビルド後バンドルに含まれるアセット一覧 ({bundlePath}):\n"
                + string.Join("\n", assetNames));

            bool hasCompanionData = false;
            foreach (var name in assetNames)
            {
                if (name.EndsWith("_companion_data.txt", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileNameWithoutExtension(name).Equals(CompanionDataAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    hasCompanionData = true;
                    break;
                }
            }

            if (!hasCompanionData)
            {
                Debug.LogError($"{nameof(CompanionSDK_Exporter)}: ビルド後バンドルに companion_data が含まれていません。"
                    + "AssetBundleBuild への companion_data アセットの追加に失敗している可能性があります。");
            }
        }
        finally
        {
            bundle?.Unload(true);
        }
    }

    /// <summary>
    /// ビルド済みバンドルを一時的にロードし、含まれるマテリアル・シェーダーが
    /// 欠落・コンパイルエラーなく同梱されているかを検証する。
    /// Renderer 経由で参照されているものだけでなく、バンドルに含まれる全 Shader/Material アセットを
    /// 直接列挙して検証するため、ユーザーが独自にインポートしたカスタムシェーダーが
    /// Renderer 以外（ParticleSystem、UI 等）からのみ参照されているケースも検出できる。
    /// シェーダーが見つからない・コンパイルエラーがある・URP 以外のパイプライン向けのものは
    /// SDK-ASSET-002（Critical）、確認を勧めるだけのものは Warning として返す（空なら問題なし）。
    /// RenderPipeline タグのないシェーダーは URP で描画できることもあるため、警告にとどめる。
    /// </summary>
    private static List<ErrorContent> VerifyBundleAssets(string bundlePath)
    {
        var issues = new List<ErrorContent>();
        string assetCode = $"[{CharacterPackageErrorCodes.AssetUnsupportedShader}] ";
        AssetBundle bundle = null;
        try
        {
            bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null)
            {
                issues.Add(new ErrorContent("検証のためのバンドル読み込みに失敗しました。", ErrorLevel.Critical));
                return issues;
            }

            // ─ バンドルに含まれる全 Shader アセットを直接検証する（コンパイルエラーの有無） ─
            foreach (var shader in bundle.LoadAllAssets<Shader>())
            {
                if (shader == null) continue;

                if (ShaderUtil.ShaderHasError(shader))
                {
                    issues.Add(new ErrorContent(assetCode + $"シェーダー '{shader.name}' にコンパイルエラーがあります。Console でエラー内容を確認してください。", ErrorLevel.Critical));
                }
            }

            // ─ バンドルに含まれる全 Material アセットを直接検証する
            //   （Renderer 以外から参照されているマテリアルも含め、取りこぼしなく検出する） ─
            foreach (var material in bundle.LoadAllAssets<Material>())
            {
                if (material == null) continue;

                if (material.shader == null || material.shader.name == "Hidden/InternalErrorShader")
                {
                    issues.Add(new ErrorContent(assetCode + $"マテリアル '{material.name}' のシェーダーが見つかりません（同梱に失敗している可能性があります）", ErrorLevel.Critical));
                    continue;
                }

                // シェーダーアセット自体は実体としてバンドルに同梱されるため、DesktopAgent 側に
                // 同じパッケージがインストールされていなくても動作する。ただし RenderPipeline タグが
                // DesktopAgent の採用する URP（UniversalPipeline）と異なる場合は描画できない。
                string renderPipelineTag = material.GetTag("RenderPipeline", true, string.Empty);
                if (string.IsNullOrEmpty(renderPipelineTag))
                {
                    issues.Add(new ErrorContent(
                        $"マテリアル '{material.name}' のシェーダー '{material.shader.name}' は描画するパイプラインを指定していません。"
                        + "URP で正しく表示されるか、DesktopAgent で確認してください。", ErrorLevel.Warning));
                }
                else if (!string.Equals(renderPipelineTag, ExpectedRenderPipelineTag, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new ErrorContent(assetCode +
                        $"マテリアル '{material.name}' のシェーダーは RenderPipeline='{renderPipelineTag}' 向けです。"
                        + $"DesktopAgent は Universal Render Pipeline（{ExpectedRenderPipelineTag}）のシェーダーしか描画できません。", ErrorLevel.Critical));
                }
            }

            // ─ プレハブの Renderer 経由でも、マテリアルスロット自体の未設定を検出する ─
            foreach (var assetName in bundle.GetAllAssetNames())
            {
                if (!assetName.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;

                string prefabName = Path.GetFileNameWithoutExtension(assetName);
                var prefab = bundle.LoadAsset<GameObject>(prefabName);
                if (prefab == null) continue;

                foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length; i++)
                    {
                        if (materials[i] == null)
                        {
                            issues.Add(new ErrorContent($"{renderer.gameObject.name} のマテリアルスロット[{i}]が未設定です", ErrorLevel.Warning));
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            issues.Add(new ErrorContent($"検証中にエラーが発生しました: {ex.Message}", ErrorLevel.Critical));
        }
        finally
        {
            bundle?.Unload(true);
        }

        return issues;
    }

    /// <summary>
    /// エクスポート対象プレハブのヒエラルキー内にある、組み込み型ではない全カスタムスクリプト
    /// （MonoBehaviour）について、スクリプト名・アセットパス・GUID を Console に一覧出力する。
    /// CompanionDescripter は companion_data（JSON）経由で受け渡されるためバンドルには含まれないが、
    /// VRM/uLipSync 等、他のカスタムスクリプトが DesktopAgent 側で Missing Script になった場合は、
    /// この一覧と DesktopAgent プロジェクト側の対応スクリプトの GUID を突き合わせることで
    /// どのコンポーネントが原因かを特定できる。
    /// </summary>
    private static void LogAllCustomScriptGuids(string assetPath)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (prefab == null) return;

        var lines = new List<string>();
        foreach (var behaviour in prefab.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null) continue;

            var script = MonoScript.FromMonoBehaviour(behaviour);
            if (script == null) continue;

            string scriptAssetPath = AssetDatabase.GetAssetPath(script);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long _);

            lines.Add($"  - GameObject '{behaviour.gameObject.name}' : {behaviour.GetType().FullName} "
                + $"(guid={guid}, path={scriptAssetPath})");
        }

        if (lines.Count == 0)
        {
            Debug.Log($"{nameof(CompanionSDK_Exporter)}: カスタムスクリプト（MonoBehaviour）はヒエラルキー内に見つかりませんでした: {assetPath}");
            return;
        }

        Debug.Log(
            $"{nameof(CompanionSDK_Exporter)}: エクスポート対象ヒエラルキー内のカスタムスクリプト一覧 ({assetPath}):\n"
            + string.Join("\n", lines)
            + "\n\nDesktopAgent 側でこのバンドルの読み込み時に Missing Script が発生する場合は、"
            + "上記 GUID のいずれかが DesktopAgent プロジェクト内の対応スクリプトの GUID と一致していません。"
            + "対応する .cs.meta の guid を比較・同期してください（CompanionDescripter 自体は対象外）。");
    }

    /// <summary>
    /// プレハブ内に CompanionDescripter が残っている場合は取り除き（バンドルに含めないため）、
    /// 現在の入力内容から <see cref="CompanionCharacterData"/> を作成して JSON の TextAsset として
    /// 書き出す。MonoBehaviour の型を直接バンドルへ含めると、SDK プロジェクトと DesktopAgent
    /// プロジェクトのスクリプト GUID が完全に一致しない限り「Missing Script」になり得るため、
    /// 代わりに JSON（プレーンテキスト）としてデータを受け渡す。
    /// DesktopAgent 側は読み込み時にこの JSON を解析し、自身の CompanionDescripter を
    /// 新規にアタッチしてデータを設定する。
    /// </summary>
    /// <param name="assetPath">プレハブアセットのパス。</param>
    /// <param name="companionDataAssetPath">書き出した JSON アセットのパス（成功時）。</param>
    private static bool MergeAnimatorControllerIntoPrefab(string assetPath, out string mergedControllerPath, List<CharacterPackageIssue> issues)
    {
        // アニメーションの設定（CompanionAnimationSettings）を既定のコントローラーにマージし、プレハブの Animator に設定する（spec/sdk.md §2.5）。
        // Animator にもとから設定されているコントローラーは使わない。設定のコンポーネントはバンドルに入れないので取り除く
        string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/') ?? GeneratedAssetsFolder;
        mergedControllerPath = $"{dir}/{Path.GetFileNameWithoutExtension(assetPath)}_controller.controller";

        GameObject editableRoot = PrefabUtility.LoadPrefabContents(assetPath);
        if (editableRoot == null) return false;

        try
        {
            var animator = editableRoot.GetComponent<Animator>();
            if (animator == null) return false;

            var settings = editableRoot.GetComponent<CompanionAnimationSettings>();
            bool isHumanoid = animator.avatar != null && animator.avatar.isHuman;
            var face = CompanionFaceTools.Find(editableRoot);
            var result = CompanionControllerMerger.Build(settings, isHumanoid, mergedControllerPath, face != null ? face.ExpressionClips() : null);
            if (result.Controller == null) return false;

            if (animator.runtimeAnimatorController != null)
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnAnimatorControllerReplaced,
                    animator.runtimeAnimatorController.name, isError: false));
            }
            issues.AddRange(result.Issues);

            //状態に置いたエフェクトの指定を、キャラクターの中で確かめる（spec/sdk.md §2.7）
            var effectStates = new List<CompanionEffectState>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(mergedControllerPath))
            {
                if (asset is CompanionEffectState effectState) effectStates.Add(effectState);
            }
            CompanionEffectState.CollectIssues(effectStates, editableRoot.transform, issues);

            animator.runtimeAnimatorController = result.Controller;
            animator.applyRootMotion = false;
            if (settings != null)
            {
                UnityEngine.Object.DestroyImmediate(settings, true);
            }

            PrefabUtility.SaveAsPrefabAsset(editableRoot, assetPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(editableRoot);
        }

        foreach (var issue in issues)
        {
            if (issue.isError) Debug.LogError($"{nameof(CompanionSDK_Exporter)}: {issue}");
            else Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: {issue}");
        }
        return true;
    }

    /// <summary>
    /// 行動の選び方を、ターゲットの CompanionAnimationSettings から読む（ビルド用のプレハブからは、マージのときに取り除いているため）。
    /// 設定がなければ、enabled が false のもの（アプリの既定値を使う）
    /// </summary>
    private CompanionActionSettings ReadActionSettings()
    {
        var settings = _target != null ? _target.GetComponent<CompanionAnimationSettings>() : null;
        if (settings == null || settings.actions == null) return new CompanionActionSettings();

        return JsonUtility.FromJson<CompanionActionSettings>(JsonUtility.ToJson(settings.actions));
    }

    /// <summary>キャラクターの構成（設定のコンポーネント・スクリプト）の問題を、利用者向けの文章にする（spec/sdk.md §3）</summary>
    private static string DescribeCharacterIssue(CharacterPackageIssue issue)
    {
        string summary = issue.code switch
        {
            CharacterPackageErrorCodes.CharUnsupportedScript => "アプリにないスクリプトが付いています（アプリでは Missing Script になります）。取り除いてください",
            CharacterPackageErrorCodes.CharReferenceOutside => "設定が、キャラクターの外のオブジェクトを指しています",
            CharacterPackageErrorCodes.WarnAmbiguousObjectPath => "設定が指すオブジェクトと同じ名前の兄弟があります（アプリでは別のオブジェクトを指すことがあります）。名前を変えてください",
            CharacterPackageErrorCodes.WarnMultipleSpeechBubbleAnchors => "同じ側（左・右）の吹き出しの基準点が複数あります（ヒエラルキーで最初のものを使います）",
            CharacterPackageErrorCodes.WarnSpringJointNotChild => "揺れモノの関節が親子でつながっていません（その区間は回っても先が付いてきません）",
            CharacterPackageErrorCodes.WarnSpringTooShort => "揺れモノの関節が 2 つ未満です（揺れないので書き出しません）",
            CharacterPackageErrorCodes.WarnEffectNotFound => "状態に置いたエフェクトが、キャラクターの中に見つかりません（その指定は何もしません）",
            CharacterPackageErrorCodes.WarnEffectPlaysOnAwake => "エフェクトが最初から再生されます（オブジェクトを非アクティブにするか、Play On Awake を切ってください）",
            CharacterPackageErrorCodes.WarnBlendShapeNotFound => "口の形のシェイプキーが見つかりません（その指定は書き出しません）",
            CharacterPackageErrorCodes.WarnMultipleFaces => "表情とリップシンクの設定（CompanionFace）が複数あります（ヒエラルキーで最初のものを使います）",
            _ => null,
        };
        if (summary == null) return DescribeAnimationIssue(issue);
        return string.IsNullOrEmpty(issue.detail) ? $"[{issue.code}] {summary}" : $"[{issue.code}] {summary}（{issue.detail}）";
    }

    /// <summary>アニメーションの問題を、利用者向けの文章にする（spec/sdk.md §3）。補足（英語）は後ろに付ける</summary>
    private static string DescribeAnimationIssue(CharacterPackageIssue issue)
    {
        string summary = issue.code switch
        {
            CharacterPackageErrorCodes.AnimReservedParameterType => "アプリが使うパラメーター名を、違う型で作っています",
            CharacterPackageErrorCodes.AnimUnsupportedBehaviour => "MatieCoreSDK にない StateMachineBehaviour が付いています（アプリでは動きません）",
            CharacterPackageErrorCodes.AnimOverrideController => "AnimatorOverrideController は使えません。AnimatorController を指定してください",
            CharacterPackageErrorCodes.WarnAnyStateRemoved => "状態の中身の Any State の遷移を取り除きました",
            CharacterPackageErrorCodes.WarnTransitionDropped => "中身の外を指す遷移を取り除きました",
            CharacterPackageErrorCodes.WarnWalkTagReplaced => "歩きの状態のタグを Walk に置き換えました",
            CharacterPackageErrorCodes.WarnDefaultClipMissing => "既定の動きのクリップが見つからなかった状態は、動きのない状態になります",
            CharacterPackageErrorCodes.WarnGenericStateNoMotion => "Generic のキャラクターで、コントローラーを指定しなかった状態は動きがありません",
            CharacterPackageErrorCodes.WarnExpressionMovesBones => "表情のレイヤーのクリップが、ブレンドシェイプ以外を動かしています",
            CharacterPackageErrorCodes.WarnAnimatorControllerReplaced => "Animator に設定されていたコントローラーは使わず、アニメーションの設定からマージしたものに置き換えました",
            CharacterPackageErrorCodes.WarnParameterTypeConflict => "同じ名前のパラメーターを、違う型で作っています（最初の型だけ使います）",
            CharacterPackageErrorCodes.WarnEmptyController => "指定したコントローラーにレイヤーがありません",
            CharacterPackageErrorCodes.WarnLayerDeadEnd => "ジェスチャー・表情のレイヤーに、入ったら戻らない状態があります（その状態で止まり、下の動きが見えなくなります）",
            _ => "アニメーションの設定の注意",
        };
        return string.IsNullOrEmpty(issue.detail) ? $"[{issue.code}] {summary}" : $"[{issue.code}] {summary}（{issue.detail}）";
    }

    /// <summary>
    /// 現在の入力内容から CompanionCharacterData を作り、プレハブの設定のコンポーネント（<see cref="ICompanionAuthoring"/>）に
    /// 中身を書かせてから取り除く（spec/sdk.md §2.6）。取り除いたあとにバンドルに残せないスクリプトがあるか、
    /// 設定にエラーがあれば、issues に足して false を返す（プレハブは保存しない）。問題がなければ JSON の TextAsset として書き出す
    /// </summary>
    private bool WriteCompanionDataAndStripAuthoring(string assetPath, List<CharacterPackageIssue> issues, out string companionDataAssetPath)
    {
        companionDataAssetPath = null;

        // 1. 現在の入力内容から CompanionCharacterData を作成する
        string nameValue = m_NameField?.value ?? string.Empty;

        string portraitBase64 = string.Empty;
        if (_portraitTexture != null)
        {
            try
            {
                var pngBytes = EncodeTextureToPngSafe(_portraitTexture);
                if (pngBytes != null) portraitBase64 = Convert.ToBase64String(pngBytes);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: ポートレートのエンコードに失敗しました。{ex.Message}");
            }
        }

        var data = new CompanionCharacterData
        {
            schemaVersion = CompanionCharacterData.CurrentSchemaVersion,
            characterName = nameValue,
            callName = GetEffectiveCallName(),
            personalityPrompt = m_PersonalityField?.value ?? string.Empty,
            portraitPngBase64 = portraitBase64,
            ttsEngine = _ttsEngineValue.ToString(),
            ttsServiceId = (_ttsServiceValue ?? string.Empty).Trim(),
            ttsSpeakerId = m_TtsSpeakerField?.value ?? string.Empty,
            ttsStyleId = m_TtsStyleField?.value ?? 0,
            agentServiceId = (_agentServiceValue ?? string.Empty).Trim(),
            wakeWords = BuildExportWakeWords(out _),
            actions = ReadActionSettings(),
            greetings = ParseGreetings(m_GreetingsField?.value ?? _greetingsValue),
        };

        // 2. 設定のコンポーネントに中身を書かせて取り除き、残ったスクリプトを確かめる
        GameObject editableRoot = PrefabUtility.LoadPrefabContents(assetPath);
        if (editableRoot == null) return false;

        try
        {
            CompanionAuthoring.WriteAll(editableRoot, data, issues);
            CompanionAuthoring.RemoveAll(editableRoot);
            CompanionScriptPolicy.CollectUnsupported(editableRoot, issues);
            foreach (var issue in issues)
            {
                if (issue.isError) Debug.LogError($"{nameof(CompanionSDK_Exporter)}: {issue}");
                else Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: {issue}");
            }
            if (issues.Exists(i => i.isError)) return false;

            PrefabUtility.SaveAsPrefabAsset(editableRoot, assetPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(editableRoot);
        }

        // 3. JSON として書き出し、TextAsset としてインポートする。
        // 拡張子は常に TextAsset として認識される .txt を使用する（.json は Unity バージョンや
        // 設定によって認識が揺れる可能性があるため、確実性を優先する）。
        string json = JsonUtility.ToJson(data, prettyPrint: true);
        string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/') ?? GeneratedAssetsFolder;
        string baseName = Path.GetFileNameWithoutExtension(assetPath);
        companionDataAssetPath = $"{dir}/{baseName}_companion_data.txt";

        try
        {
            File.WriteAllText(companionDataAssetPath, json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"{nameof(CompanionSDK_Exporter)}: companion_data の書き出しに失敗しました。{ex.Message}");
            companionDataAssetPath = null;
            return false;
        }

        AssetDatabase.ImportAsset(companionDataAssetPath, ImportAssetOptions.ForceUpdate);
        var importedTextAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(companionDataAssetPath);
        if (importedTextAsset == null)
        {
            Debug.LogError($"{nameof(CompanionSDK_Exporter)}: companion_data の TextAsset としてのインポートに失敗しました: {companionDataAssetPath}");
            companionDataAssetPath = null;
            return false;
        }

        Debug.Log($"{nameof(CompanionSDK_Exporter)}: companion_data を書き出しました: {companionDataAssetPath}\n{json}");
        return true;
    }

    // ─── Package (.cmpn) ────────────────────────────────────────────────────────

    /// <summary>
    /// ターゲットの CompanionDescripter に UUID を発行（未発行・重複時）して、入力内容とともに保存する。
    /// ターゲットに CompanionDescripter がなければ追加する。シーン上のオブジェクトならシーンを保存する
    /// （保存しないと次回のエクスポートで別の UUID になり、アプリで別のキャラクターとして追加されるため）。
    /// 戻り値は UUID。キャンセルされたら null（error も null）、失敗したら null と error。
    /// </summary>
    private string EnsureCharacterUuidAndSaveFields(out string error)
    {
        error = null;
        if (_target == null)
        {
            error = "ターゲットが指定されていません。";
            return null;
        }

        string targetAssetPath = AssetDatabase.GetAssetPath(_target);
        bool isAsset = !string.IsNullOrEmpty(targetAssetPath);
        if (isAsset && PrefabUtility.GetPrefabAssetType(_target) == PrefabAssetType.Model)
        {
            error = "指定されたアセットはインポートされたモデル(Model Prefab)です。シーンに配置し、見た目や機能を調整したうえで Target Model に指定してください。";
            return null;
        }

        string uuid = GetEffectiveUuid();
        bool regenerate = false;
        var duplicate = FindDuplicateUuidOwner();
        if (duplicate != null)
        {
            int choice = EditorUtility.DisplayDialogComplex("キャラクター ID の重複",
                $"「{duplicate.gameObject.name}」も同じキャラクター ID（{uuid}）を持っています。\n\n"
                + "新しい ID を発行すると、DesktopAgent では別のキャラクターとして追加されます。"
                + "今の ID のまま出力すると、DesktopAgent にある同じ ID のキャラクターを上書きします。",
                "新しい ID を発行", "キャンセル", "今の ID のまま");
            if (choice == 1) return null;
            regenerate = choice == 0;
        }

        if (regenerate || !Guid.TryParseExact(uuid, "D", out _))
        {
            uuid = Guid.NewGuid().ToString("D");
        }

        if (isAsset)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(targetAssetPath);
            try
            {
                var descriptor = root.GetComponent<CompanionDescripter>();
                if (descriptor == null) descriptor = root.AddComponent<CompanionDescripter>();
                WriteFieldsToDescriptor(descriptor, uuid);
                PrefabUtility.SaveAsPrefabAsset(root, targetAssetPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            // 保存で再インポートされたアセットを指し直す
            _target = AssetDatabase.LoadAssetAtPath<GameObject>(targetAssetPath);
            m_TargetField?.SetValueWithoutNotify(_target);
        }
        else
        {
            var descriptor = GetTargetDescriptor();
            if (descriptor == null) descriptor = Undo.AddComponent<CompanionDescripter>(_target);
            WriteFieldsToDescriptor(descriptor, uuid);

            var scene = _target.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            if (string.IsNullOrEmpty(scene.path) || !EditorSceneManager.SaveScene(scene))
            {
                Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: シーンを保存できませんでした。キャラクター ID（{uuid}）を残すため、シーンを保存してください。");
            }
        }

        _pendingUuid = string.Empty;
        UpdateUuidLabel();
        return uuid;
    }

    /// <summary>次のエクスポートで使う UUID（以前のエクスポートから読み込んだもの → ターゲットの CompanionDescripter の順）。</summary>
    private string GetEffectiveUuid()
    {
        if (Guid.TryParseExact(_pendingUuid, "D", out _)) return _pendingUuid;
        return GetTargetDescriptor()?.CharacterUuid ?? string.Empty;
    }

    /// <summary>
    /// DesktopAgent に同じ UUID のキャラクターが読み込み済みなら、上書きになることを確かめる（spec/data.md §3）。
    /// 続けるなら true。DesktopAgent のデータが見つからない場合は確かめない。
    /// </summary>
    private bool ConfirmOverwriteInApp(string characterUuid)
    {
        LoadAppData();
        var loaded = _appData.FindCharacter(characterUuid);
        if (loaded == null) return true;

        return EditorUtility.DisplayDialog("DesktopAgent のキャラクターの上書き",
            $"この PC の DesktopAgent には、同じキャラクター ID のキャラクター「{loaded.displayName}」が読み込まれています。\n\n"
            + "出力したパッケージを DesktopAgent に追加すると、そのキャラクターが新しい内容で置き換えられます"
            + "（アプリの設定でキャラクターごとに変えた内容は残ります）。\n\n"
            + $"キャラクター ID: {characterUuid}",
            "出力する", "キャンセル");
    }

    /// <summary>入力内容と UUID を CompanionDescripter に書き込む（次回にターゲットを選んだときに読み込まれる）。</summary>
    private void WriteFieldsToDescriptor(CompanionDescripter descriptor, string uuid)
    {
        var so = new SerializedObject(descriptor);
        so.FindProperty("characterUuid").stringValue = uuid;
        so.FindProperty("characterName").stringValue = m_NameField?.value ?? _nameValue ?? string.Empty;
        so.FindProperty("callName").stringValue = m_CallNameField?.value ?? _callNameValue ?? string.Empty;
        so.FindProperty("personalityPrompt").stringValue = m_PersonalityField?.value ?? _personalityValue ?? string.Empty;
        so.FindProperty("portrait").objectReferenceValue = _portraitTexture;

        var tts = so.FindProperty("ttsProfile");
        tts.FindPropertyRelative("engine").enumValueIndex = (int)_ttsEngineValue;
        tts.FindPropertyRelative("serviceId").stringValue = (_ttsServiceValue ?? string.Empty).Trim();
        tts.FindPropertyRelative("speakerId").stringValue = _ttsSpeakerValue ?? string.Empty;
        tts.FindPropertyRelative("styleId").intValue = _ttsStyleValue;
        so.FindProperty("agentServiceId").stringValue = (_agentServiceValue ?? string.Empty).Trim();

        var greetingsProp = so.FindProperty("greetings");
        if (greetingsProp != null)
        {
            var greetings = ParseGreetings(m_GreetingsField?.value ?? _greetingsValue);
            greetingsProp.arraySize = greetings.Count;
            for (int i = 0; i < greetings.Count; i++)
            {
                greetingsProp.GetArrayElementAtIndex(i).stringValue = greetings[i];
            }
        }

        var wakeWords = so.FindProperty("wakeWords");
        var entered = _wakeWords.FindAll(w => w != null);
        wakeWords.arraySize = entered.Count;
        for (int i = 0; i < entered.Count; i++)
        {
            var element = wakeWords.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("language").stringValue = entered[i].language ?? WakeWord.LanguageJapanese;
            element.FindPropertyRelative("phrase").stringValue = entered[i].phrase ?? string.Empty;
        }

        so.ApplyModifiedProperties();
    }

    /// <summary>開いているシーンで、ターゲットと同じ UUID を持つ別の CompanionDescripter を探す（オブジェクトを複製した場合など）。</summary>
    private CompanionDescripter FindDuplicateUuidOwner()
    {
        var own = GetTargetDescriptor();
        string uuid = GetEffectiveUuid();
        if (string.IsNullOrEmpty(uuid)) return null;

        foreach (var other in UnityEngine.Object.FindObjectsByType<CompanionDescripter>(FindObjectsInactive.Include))
        {
            if (other != own && other.CharacterUuid == uuid) return other;
        }

        return null;
    }

    /// <summary>
    /// ルートの pivot（着地点）として使えるか（SDK-CHAR-004）: 位置・回転・スケールが数値で、スケールがすべて正。
    /// </summary>
    private static bool IsValidRootPivot(Transform root)
    {
        Vector3 p = root.localPosition;
        Quaternion r = root.localRotation;
        Vector3 s = root.localScale;
        bool finite = IsFinite(p.x) && IsFinite(p.y) && IsFinite(p.z)
            && IsFinite(r.x) && IsFinite(r.y) && IsFinite(r.z) && IsFinite(r.w)
            && IsFinite(s.x) && IsFinite(s.y) && IsFinite(s.z);
        return finite && s.x > 0f && s.y > 0f && s.z > 0f;
    }

    private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    /// <summary>ビルドするプレハブが、ターゲットと同じ数のオブジェクトを持つか（SDK-CHAR-005）。</summary>
    private static bool IsHierarchyPreserved(GameObject target, string prefabAssetPath)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabAssetPath);
        if (target == null || prefab == null) return false;

        int expected = target.GetComponentsInChildren<Transform>(true).Length;
        int actual = prefab.GetComponentsInChildren<Transform>(true).Length;
        if (expected != actual)
        {
            Debug.LogError($"{nameof(CompanionSDK_Exporter)}: プレハブのオブジェクトの数がターゲットと違います（ターゲット {expected}、プレハブ {actual}）: {prefabAssetPath}");
            return false;
        }

        return true;
    }

    private CharacterPackageManifest BuildManifest(string characterUuid, string modelEntry)
    {
        var sdkPackage = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CompanionSDK_Exporter).Assembly);
        var animator = _target != null ? _target.GetComponent<Animator>() : null;
        string displayName = !string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value.Trim() : (_target != null ? _target.name : "character");

        return new CharacterPackageManifest
        {
            sdkPackageId = sdkPackage?.name ?? "com.antem0613.matie-companionsdk",
            sdkPackageVersion = sdkPackage?.version ?? "0.0.0",
            desktopAgentCompatibility = CharacterPackage.DesktopAgentCompatibility,
            characterId = characterUuid,
            displayName = displayName,
            model = new CharacterPackageModel { entry = modelEntry },
            capabilities = new CharacterPackageCapabilities(),
            rigType = animator != null && animator.avatar != null && animator.avatar.isHuman ? CharacterPackage.RigHumanoid : CharacterPackage.RigGeneric,
            unityVersion = Application.unityVersion,
            buildTarget = CharacterPackage.BuildTarget,
            coreSdkVersion = CoreSdkInfo.Version,
            defaultControllerVersion = CharacterPackage.DefaultControllerVersion,
        };
    }

    [Serializable]
    private class PackageUnityInfo
    {
        public string unity = "";
        public string unityRelease = "";
    }

    private static string s_unityVersionMessage;
    private static bool s_unityVersionChecked;

    /// <summary>
    /// プロジェクトの Unity が SDK の対応する Unity（package.json の unity / unityRelease）と違えば、更新か作り直しを勧める文を返す
    /// （DesktopAgent は Unity のメジャー・マイナーが違うパッケージを読み込まない。spec/sdk.md §1.4）。
    /// </summary>
    private static string GetUnityVersionMismatchMessage()
    {
        if (s_unityVersionChecked) return s_unityVersionMessage;
        s_unityVersionChecked = true;

        var sdkPackage = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CompanionSDK_Exporter).Assembly);
        if (sdkPackage == null) return null;

        PackageUnityInfo info;
        try
        {
            info = JsonUtility.FromJson<PackageUnityInfo>(File.ReadAllText(Path.Combine(sdkPackage.resolvedPath, "package.json")));
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"{nameof(CompanionSDK_Exporter)}: SDK の package.json を読めませんでした: {ex.Message}");
            return null;
        }

        if (info == null || string.IsNullOrEmpty(info.unity)) return null;

        string supported = string.IsNullOrEmpty(info.unityRelease) ? info.unity : $"{info.unity}.{info.unityRelease}";
        if (CharacterPackageValidator.IsUnityCompatible(info.unity, Application.unityVersion)) return null;

        s_unityVersionMessage = $"この SDK は Unity {supported} 用です（プロジェクトは {Application.unityVersion}）。"
            + $"DesktopAgent は Unity {info.unity} 以外で作ったキャラクターを読み込めません。プロジェクトの Unity を更新するか、Unity {supported} でプロジェクトを作り直してください。";
        return s_unityVersionMessage;
    }
}
