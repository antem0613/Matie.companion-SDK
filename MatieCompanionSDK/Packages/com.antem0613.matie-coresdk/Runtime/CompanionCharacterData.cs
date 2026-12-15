using System;
using System.Collections.Generic;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// キャラクターのメタデータ（呼び名・起動ワード・性格設定プロンプト・ポートレート・TTS プロファイル等）を
    /// プレーンなデータとして受け渡すためのコンテナ。JsonUtility 互換。
    /// MatieCompanionSDK はこのクラスを JSON 化した TextAsset をキャラクターバンドルに同梱し、
    /// DesktopAgent はそれを読み取ってキャラクターを構成する。
    /// </summary>
    [Serializable]
    public class CompanionCharacterData
    {
        /// <summary>
        /// 現在のスキーマバージョン。
        /// 1.1: wakeWords を追加。1.2: ttsServiceId・agentServiceId を追加。1.3: actions を追加。1.4: greetings を追加。1.5: speechBubbleAnchor・springBone を追加。1.6: speechBubbleAnchor を左右に分ける（hasLeft・leftOffset・hasRight・rightOffset）。1.7: face（表情とリップシンク）を追加。1.8: face の表情をシェイプキーの組からアニメーションクリップ（コントローラーの表情のレイヤー）にする（face.expressions をやめ、face.emotions を追加）。
        /// </summary>
        public const string CurrentSchemaVersion = "1.8";

        public string schemaVersion = CurrentSchemaVersion;

        /// <summary>
        /// 使わない（キャラクターの ID は .cmpn のマニフェストの characterId（UUID））。
        /// 古いバンドルの読み込みを壊さないために残している（spec/sdk.md §1.3）。
        /// </summary>
        public int characterId = 0;
        public string characterName = "";

        /// <summary>LLM のプロンプト等で使用する呼ばれ方。</summary>
        public string callName = "";
        public string personalityPrompt = "";

        /// <summary>ポートレート画像の PNG バイト列を Base64 エンコードしたもの。未設定の場合は空文字。</summary>
        public string portraitPngBase64 = "";

        /// <summary>TTS エンジン種別の名前（例: "Coeiroink"）。アプリは使わない（エンジンはサービスの設定で決まる）。</summary>
        public string ttsEngine = "Coeiroink";
        public string ttsSpeakerId = "";
        public int ttsStyleId = 0;

        /// <summary>
        /// キャラクターの既定の TTS のサービスの id（schemaVersion 1.2 以降）。アプリに登録済みのサービスから選ぶ。
        /// 空なら指定なし（アプリの既定を使う）。アプリでの優先順位は DesktopAgent の spec/data.md §2.2。
        /// </summary>
        public string ttsServiceId = "";

        /// <summary>キャラクターの既定のエージェントのサービスの id（schemaVersion 1.2 以降）。空なら指定なし。</summary>
        public string agentServiceId = "";

        /// <summary>
        /// 音声でキャラクターを呼び出す起動ワード（schemaVersion 1.1 以降）。
        /// 空の場合、利用側は <see cref="callName"/> から <see cref="WakeWord.CreateDefaults"/> で生成する。
        /// </summary>
        public List<WakeWord> wakeWords = new List<WakeWord>();

        /// <summary>
        /// 行動の重み・続ける時間・歩く距離（schemaVersion 1.3 以降）。enabled が false（古いデータも含む）なら、アプリの既定値を使う。
        /// </summary>
        public CompanionActionSettings actions = new CompanionActionSettings();

        /// <summary>
        /// 出現したときのあいさつの候補（schemaVersion 1.4 以降）。アプリはこの中からランダムに 1 つ選んで話す。
        /// 空（古いデータも含む）なら、アプリの既定のあいさつを使う。
        /// </summary>
        public List<string> greetings = new List<string>();

        /// <summary>吹き出しの基準点（schemaVersion 1.5 以降。左右に分けたのは 1.6 以降）。enabled が false（古いデータも含む）なら、アプリの既定の決め方を使う</summary>
        public CompanionSpeechBubbleAnchor speechBubbleAnchor = new CompanionSpeechBubbleAnchor();

        /// <summary>揺れモノ（schemaVersion 1.5 以降）。空（古いデータも含む）なら揺れモノなし</summary>
        public CompanionSpringBoneData springBone = new CompanionSpringBoneData();

        /// <summary>表情とリップシンク（schemaVersion 1.7 以降。1.8 から表情はアニメーションクリップ）。空（古いデータも含む）なら、表情も口も動かさない</summary>
        public CompanionFaceData face = new CompanionFaceData();

        /// <summary>
        /// 有効な起動ワードを返す。<see cref="wakeWords"/> が空の場合は呼び名（未設定なら名前）から既定値を生成する。
        /// </summary>
        public List<WakeWord> GetEffectiveWakeWords()
        {
            var result = new List<WakeWord>();
            if (wakeWords != null)
            {
                foreach (var wakeWord in wakeWords)
                {
                    if (wakeWord != null && !string.IsNullOrWhiteSpace(wakeWord.phrase))
                    {
                        result.Add(wakeWord);
                    }
                }
            }

            if (result.Count == 0)
            {
                string fallback = string.IsNullOrWhiteSpace(callName) ? characterName : callName;
                result.AddRange(WakeWord.CreateDefaults(fallback));
            }

            return result;
        }
    }
}
