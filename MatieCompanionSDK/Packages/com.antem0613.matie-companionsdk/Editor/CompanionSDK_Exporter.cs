using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// キャラクタープレハブに CompanionDescripter の内容（名前・呼び名・性格設定プロンプト・
/// ポートレート・TTS プロファイル）を書き込み、単一の AssetBundle ファイルとして出力する
/// エディタウィンドウ。
/// 出力ファイルは DesktopAgent の persistentDataPath/Characters/&lt;フォルダ名&gt;/character.bundle
/// に配置することで、既存の CharacterCatalog の自動検出に乗る想定。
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
    private const string ExportedBundleFileName = "character.bundle";

    private ObjectField m_TargetField;
    private Image m_PortraitImage;
    private TextField m_NameField;
    private TextField m_PersonalityField;
    private EnumField m_TtsEngineField;
    private TextField m_TtsSpeakerField;
    private IntegerField m_TtsStyleField;
    private Button m_CaptureButton;
    private Button m_LoadButton;
    private Button m_ExportButton;

    [SerializeField] private GameObject _target;
    [SerializeField] private Texture2D _portraitTexture;
    [SerializeField] private string _nameValue = string.Empty;
    [SerializeField] private string _personalityValue = string.Empty;
    [SerializeField] private CompanionDescripter.TtsEngine _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
    [SerializeField] private string _ttsSpeakerValue = string.Empty;
    [SerializeField] private int _ttsStyleValue = 0;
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
        m_PortraitImage = root.Q<Image>("portrait-image");
        m_NameField = root.Q<TextField>("name-field");
        m_PersonalityField = root.Q<TextField>("personality-field");
        m_TtsEngineField = root.Q<EnumField>("tts-engine-field");
        m_TtsSpeakerField = root.Q<TextField>("tts-speaker-field");
        m_TtsStyleField = root.Q<IntegerField>("tts-style-field");
        m_CaptureButton = root.Q<Button>("capture-portrait-button");
        m_LoadButton = root.Q<Button>("load-portrait-button");
        m_ExportButton = root.Q<Button>("export-button");

        m_ErrorListContainer = root.Q<VisualElement>("errorlist-container");

        // EnumField は UXML 上で型を指定していないため、コードから初期化する
        // （タブ切替・ドメインリロード等でウィンドウが再生成された場合は、保持していた値で初期化する）
        m_TtsEngineField?.Init(_ttsEngineValue);

        if (m_TargetField != null) m_TargetField.RegisterValueChangedCallback(OnTargetChanged);
        if (m_NameField != null) m_NameField.RegisterValueChangedCallback(evt => { _nameValue = evt.newValue; Validate(); });
        if (m_PersonalityField != null) m_PersonalityField.RegisterValueChangedCallback(evt => { _personalityValue = evt.newValue; Validate(); });
        if (m_TtsEngineField != null) m_TtsEngineField.RegisterValueChangedCallback(evt => _ttsEngineValue = (CompanionDescripter.TtsEngine)evt.newValue);
        if (m_TtsSpeakerField != null) m_TtsSpeakerField.RegisterValueChangedCallback(evt => { _ttsSpeakerValue = evt.newValue; Validate(); });
        if (m_TtsStyleField != null) m_TtsStyleField.RegisterValueChangedCallback(evt => _ttsStyleValue = evt.newValue);

        if (m_CaptureButton != null) m_CaptureButton.clicked += OnCapturePortraitClicked;
        if (m_LoadButton != null) m_LoadButton.clicked += OnLoadPortraitFromFileClicked;
        if (m_ExportButton != null) m_ExportButton.clicked += OnExportClicked;

        // ウィンドウが再生成された場合（出力後、タブ切替、ドメインリロード等）でも、
        // 保持していた入力内容・ターゲット・ポートレート画像をそのまま復元する
        m_TargetField?.SetValueWithoutNotify(_target);
        ApplyValuesToFields();
        Validate();
    }

    // ─── Target selection ──────────────────────────────────────────────────────

    private void OnTargetChanged(ChangeEvent<UnityEngine.Object> evt)
    {
        _target = evt.newValue as GameObject;

        CompanionDescripter existing = _target != null ? _target.GetComponent<CompanionDescripter>() : null;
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
                m_NameField?.SetValueWithoutNotify(_nameValue);
            }
        }

        Validate();
    }

    private void LoadFieldsFromDescriptor(CompanionDescripter descriptor)
    {
        var so = new SerializedObject(descriptor);

        _nameValue = so.FindProperty("characterName")?.stringValue ?? string.Empty;
        _personalityValue = so.FindProperty("personalityPrompt")?.stringValue ?? string.Empty;

        var ttsProp = so.FindProperty("ttsProfile");
        if (ttsProp != null)
        {
            var engineProp = ttsProp.FindPropertyRelative("engine");
            _ttsEngineValue = engineProp != null
                ? (CompanionDescripter.TtsEngine)engineProp.enumValueIndex
                : CompanionDescripter.TtsEngine.Coeiroink;
            _ttsSpeakerValue = ttsProp.FindPropertyRelative("speakerId")?.stringValue ?? string.Empty;
            _ttsStyleValue = ttsProp.FindPropertyRelative("styleId")?.intValue ?? 0;
        }
        else
        {
            _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
            _ttsSpeakerValue = string.Empty;
            _ttsStyleValue = 0;
        }

        _portraitTexture = so.FindProperty("portrait")?.objectReferenceValue as Texture2D;

        ApplyValuesToFields();
    }

    private void ResetFieldsToDefault()
    {
        _nameValue = string.Empty;
        _personalityValue = string.Empty;
        _ttsEngineValue = CompanionDescripter.TtsEngine.Coeiroink;
        _ttsSpeakerValue = string.Empty;
        _ttsStyleValue = 0;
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
        m_PersonalityField?.SetValueWithoutNotify(_personalityValue);
        m_TtsEngineField?.SetValueWithoutNotify(_ttsEngineValue);
        m_TtsSpeakerField?.SetValueWithoutNotify(_ttsSpeakerValue);
        m_TtsStyleField?.SetValueWithoutNotify(_ttsStyleValue);
        UpdatePortraitPreview();
    }

    private void UpdatePortraitPreview()
    {
        if (m_PortraitImage == null) return;
        m_PortraitImage.image = _portraitTexture;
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

        if (_target == null)
        {
            errors.Add(new ErrorContent("キャラクターのデータが見つかりません", ErrorLevel.Critical));
            hasCritical = true;
        }
        else
        {
            if (_target.GetComponent<Animator>() == null)
            {
                errors.Add(new ErrorContent("ルートオブジェクトに Animator がアタッチされていません", ErrorLevel.Critical));
                hasCritical = true;
            }

            if (HasMissingScripts(_target))
            {
                errors.Add(new ErrorContent("ヒエラルキー内に Missing Script（見つからないスクリプト）のコンポーネントがあります。プレハブとして保存できないため、該当コンポーネントを削除してください。", ErrorLevel.Critical));
                hasCritical = true;
            }

            if (string.IsNullOrWhiteSpace(m_NameField?.value))
                errors.Add(new ErrorContent("名前が未入力です（GameObject 名で代用されます）", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(m_PersonalityField?.value))
                errors.Add(new ErrorContent("性格設定プロンプトが未入力です", ErrorLevel.Warning));

            if (_portraitTexture == null)
                errors.Add(new ErrorContent("ポートレート画像が未設定です", ErrorLevel.Warning));

            if (string.IsNullOrWhiteSpace(m_TtsSpeakerField?.value))
                errors.Add(new ErrorContent("TTS の話者ID (speakerId) が未入力です", ErrorLevel.Warning));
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

        string assetPath = ResolveOrSnapshotPrefabAssetPath(_target, out string resolveError, out bool isTemporarySnapshot);
        if (string.IsNullOrEmpty(assetPath))
        {
            EditorUtility.DisplayDialog("エクスポート不可", resolveError ?? "ターゲットのプレハブアセットを特定できませんでした。", "OK");
            return;
        }

        try
        {
            if (!WriteDescriptorToPrefab(assetPath))
            {
                EditorUtility.DisplayDialog("エクスポート失敗", "CompanionDescripter の書き込みに失敗しました。", "OK");
                return;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "CompanionSDK_Export_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // 依存しているマテリアル・シェーダー・テクスチャ等を確実に単一バンドルへ同梱するため、
                // 依存アセットに付与されている可能性のあるレガシーな AssetBundle 名を一時的にクリアする
                var dependencyPaths = CollectDependencyAssetPaths(assetPath);
                var restoreBundleNames = ClearLegacyAssetBundleNames(dependencyPaths);

                AssetBundleManifest manifest;
                try
                {
                    var build = new AssetBundleBuild
                    {
                        assetBundleName = ExportedBundleFileName,
                        assetNames = new[] { assetPath },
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

                // マテリアル・シェーダー・テクスチャが実際に同梱されているかを検証する
                var missingAssetWarnings = VerifyBundleAssets(builtBundlePath);

                string defaultFileName = SanitizeFileName(
                    !string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : (_target != null ? _target.name : "character"));

                string savePath = EditorUtility.SaveFilePanel(
                    "キャラクターバンドルを出力",
                    "",
                    defaultFileName,
                    "bundle");

                if (string.IsNullOrEmpty(savePath)) return;

                File.Copy(builtBundlePath, savePath, overwrite: true);

                string resultMessage = $"キャラクターバンドルを出力しました:\n{savePath}\n\n" +
                    "DesktopAgent に取り込むには、\n" +
                    "persistentDataPath/Characters/<フォルダ名>/ 以下に配置してください。";

                if (missingAssetWarnings.Count > 0)
                {
                    resultMessage += "\n\n⚠ 以下のマテリアル/シェーダーが見つからない可能性があります:\n"
                        + string.Join("\n", missingAssetWarnings);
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
        }
    }

    /// <summary>
    /// ターゲットからビルド対象のプレハブアセットパスを解決する。
    /// ・プロジェクトのプレハブアセット（Model Prefab を除く）を直接指定した場合はそのまま使用する。
    /// ・ヒエラルキー上のオブジェクトの場合は、プレハブ化されているかどうかを問わず、
    ///   シーンで見た目や機能を調整した「現在の状態」をそのまま新規の一時プレハブとしてスナップショットし、
    ///   それをビルドに使用する（既存のプレハブアセットへの Apply は行わないため、
    ///   Model Prefab のインスタンスでも安全に扱える。元の対象や既存アセットは一切変更しない）。
    /// </summary>
    private string ResolveOrSnapshotPrefabAssetPath(GameObject target, out string errorMessage, out bool isTemporarySnapshot)
    {
        errorMessage = null;
        isTemporarySnapshot = false;
        if (target == null) return null;

        // プロジェクトのプレハブアセットを直接指定している場合はそのまま使用する
        string directAssetPath = AssetDatabase.GetAssetPath(target);
        if (!string.IsNullOrEmpty(directAssetPath))
        {
            if (PrefabUtility.GetPrefabAssetType(target) == PrefabAssetType.Model)
            {
                errorMessage = "指定されたアセットはインポートされたモデル(Model Prefab)です。シーンに配置し、見た目や機能を調整したうえで Target Model に指定してください。";
                return null;
            }
            return directAssetPath;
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

        const string snapshotDir = "Assets/CompanionSDKGenerated/ExportSnapshots";
        Directory.CreateDirectory(snapshotDir);
        AssetDatabase.Refresh();

        string baseName = SanitizeFileName(!string.IsNullOrWhiteSpace(m_NameField?.value) ? m_NameField.value : target.name);
        string assetPath = AssetDatabase.GenerateUniqueAssetPath($"{snapshotDir}/{baseName}.prefab");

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
    /// ビルド済みバンドルを一時的にロードし、プレハブ内の Renderer が参照するマテリアル・シェーダーが
    /// 欠落していないかを検証する。問題があれば警告メッセージの一覧を返す（空なら問題なし）。
    /// </summary>
    private static List<string> VerifyBundleAssets(string bundlePath)
    {
        var warnings = new List<string>();
        AssetBundle bundle = null;
        try
        {
            bundle = AssetBundle.LoadFromFile(bundlePath);
            if (bundle == null)
            {
                warnings.Add("検証のためのバンドル読み込みに失敗しました。");
                return warnings;
            }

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
                        var material = materials[i];
                        if (material == null)
                        {
                            warnings.Add($"{renderer.gameObject.name} のマテリアルスロット[{i}]が未設定です");
                            continue;
                        }

                        if (material.shader == null || material.shader.name == "Hidden/InternalErrorShader")
                        {
                            warnings.Add($"{renderer.gameObject.name} のマテリアル '{material.name}' のシェーダーが見つかりません");
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"検証中にエラーが発生しました: {ex.Message}");
        }
        finally
        {
            bundle?.Unload(true);
        }

        return warnings;
    }

    /// <summary>
    /// プレハブアセットに CompanionDescripter をアタッチ（または取得）し、
    /// SerializedObject 経由で入力内容を書き込んで保存する。
    /// </summary>
    private bool WriteDescriptorToPrefab(string assetPath)
    {
        GameObject editableRoot = PrefabUtility.LoadPrefabContents(assetPath);
        if (editableRoot == null) return false;

        try
        {
            var descriptor = editableRoot.GetComponent<CompanionDescripter>();
            if (descriptor == null) descriptor = editableRoot.AddComponent<CompanionDescripter>();

            var so = new SerializedObject(descriptor);
            string nameValue = m_NameField?.value ?? string.Empty;
            so.FindProperty("characterName").stringValue = nameValue;
            // 呼び名フォームは名前フォームと同一の役割のため、同じ値を書き込む
            so.FindProperty("callName").stringValue = nameValue;
            so.FindProperty("personalityPrompt").stringValue = m_PersonalityField?.value ?? string.Empty;
            so.FindProperty("portrait").objectReferenceValue = _portraitTexture;

            var ttsProp = so.FindProperty("ttsProfile");
            var engineValue = (CompanionDescripter.TtsEngine)(m_TtsEngineField?.value ?? CompanionDescripter.TtsEngine.Coeiroink);
            ttsProp.FindPropertyRelative("engine").enumValueIndex = (int)engineValue;
            ttsProp.FindPropertyRelative("speakerId").stringValue = m_TtsSpeakerField?.value ?? string.Empty;
            ttsProp.FindPropertyRelative("styleId").intValue = m_TtsStyleField?.value ?? 0;

            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(editableRoot, assetPath);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(editableRoot);
        }
    }
}
