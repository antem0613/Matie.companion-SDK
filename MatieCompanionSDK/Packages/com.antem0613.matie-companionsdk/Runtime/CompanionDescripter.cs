using UnityEngine;

/// <summary>
/// キャラクタープレハブのルートにアタッチするメタデータコンポーネント（SDK 側: 編集・プレビュー用）。
/// Target Model にこのコンポーネントを付与しておくと、CompanionSDK_Exporter ウィンドウが
/// 既存の値を読み込んでフォームへ反映する（プレビュー用の下書き保存先として機能する）。
///
/// 設計メモ: このコンポーネント自体はエクスポート時に出力される AssetBundle には含まれない。
/// AssetBundle はスクリプト参照を GUID で解決するため、異なる Unity プロジェクト間で
/// MonoBehaviour の型を直接共有するのは本質的に脆弱である。そのため、エクスポート時は
/// このコンポーネント（または UI 入力値）の内容を <see cref="CompanionCharacterData"/>
/// （MonoBehaviour を継承しないプレーンな JSON 互換データ）として TextAsset に書き出して
/// バンドルへ同梱し、DesktopAgent 側で読み込み時に自身の CompanionDescripter を新規アタッチして
/// 設定する方式を採る。
/// </summary>
[RequireComponent(typeof(Animator))]
public class CompanionDescripter : MonoBehaviour, ICompanionAuthoring
{
    /// <summary>キャラクターが使用する TTS エンジン種別。将来的に他エンジンを追加する想定。</summary>
    public enum TtsEngine
    {
        Coeiroink = 0,
    }

    /// <summary>
    /// キャラクターの TTS プロファイル（既定で使う TTS のサービスと話者）。
    /// <see cref="engine"/> は古いデータとの互換のために残している（エンジンはアプリのサービスの設定で決まる）。
    /// </summary>
    [System.Serializable]
    public class TtsProfile
    {
        public TtsEngine engine = TtsEngine.Coeiroink;
        /// <summary>既定で使う TTS のサービスの id（DesktopAgent に登録済みのもの。空なら指定なし）。</summary>
        public string serviceId = string.Empty;
        public string speakerId = string.Empty;
        public int styleId = 0;
    }

    [SerializeField] private string characterName = "";

    /// <summary>
    /// キャラクターの UUID（.cmpn のマニフェストの characterId）。初回のエクスポートで CompanionSDK_Exporter が発行して保存し、
    /// 以後のエクスポートでも同じ値を使う（アプリは同じ UUID のキャラクターを上書きする）。手で編集しない。
    /// </summary>
    [SerializeField] private string characterUuid = "";

    /// <summary>使わない（キャラクターの ID は <see cref="characterUuid"/>）。シーンのデータを壊さないために残している。</summary>
    [SerializeField] private int characterId = 0;

    /// <summary>キャラクターの呼び名（ユーザーから呼びかけられる際の名前）。</summary>
    [SerializeField] private string callName = "";

    /// <summary>キャラクターの性格設定プロンプト（LLM へのシステムプロンプト等に使用予定）。</summary>
    [SerializeField, TextArea(3, 10)] private string personalityPrompt = "";

    /// <summary>
    /// キャラクターのポートレート画像。
    /// エディタカメラからのキャプチャ、またはファイル読み込みで設定される。
    /// </summary>
    [SerializeField] private Texture2D portrait;

    /// <summary>キャラクターが使用する TTS プロファイル。</summary>
    [SerializeField] private TtsProfile ttsProfile = new TtsProfile();

    /// <summary>既定で使うエージェントのサービスの id（DesktopAgent に登録済みのもの。空なら指定なし）。</summary>
    [SerializeField] private string agentServiceId = "";

    /// <summary>音声でキャラクターを呼び出す起動ワード（言語ごと）。空の場合は呼び名から生成される。</summary>
    [SerializeField] private System.Collections.Generic.List<Antem0613.MatieCoreSDK.WakeWord> wakeWords = new System.Collections.Generic.List<Antem0613.MatieCoreSDK.WakeWord>();

    /// <summary>出現したときのあいさつの候補。アプリがランダムに 1 つ選んで話す。空の場合はアプリの既定のあいさつになる。</summary>
    [SerializeField] private System.Collections.Generic.List<string> greetings = new System.Collections.Generic.List<string>();

    /// <summary>
    /// キャラクターの表示名。未設定の場合は GameObject 名を返す。
    /// </summary>
    public string CharacterName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(characterName)) return characterName;
            // GameObject 名を安全に取得（破棄済みオブジェクトでも例外にしない）
            try { return gameObject != null ? gameObject.name : string.Empty; }
            catch { return string.Empty; }
        }
    }

    /// <summary>キャラクターの UUID。未発行なら空文字。</summary>
    public string CharacterUuid => characterUuid ?? string.Empty;

    /// <summary>
    /// キャラクターの呼び名。未設定の場合は <see cref="CharacterName"/> を返す。
    /// </summary>
    public string CallName => string.IsNullOrWhiteSpace(callName) ? CharacterName : callName;

    /// <summary>
    /// キャラクターの性格設定プロンプト。未設定の場合は空文字を返す。
    /// </summary>
    public string PersonalityPrompt => personalityPrompt ?? string.Empty;

    /// <summary>
    /// キャラクターのポートレート画像。未設定の場合は null を返す。
    /// </summary>
    public Texture2D Portrait => portrait;

    /// <summary>
    /// キャラクターの TTS プロファイル。未設定の場合もデフォルトインスタンスを返す。
    /// </summary>
    public TtsProfile Voice => ttsProfile ?? new TtsProfile();

    /// <summary>既定で使うエージェントのサービスの id。未設定の場合は空文字を返す。</summary>
    public string AgentServiceId => agentServiceId ?? string.Empty;
}
