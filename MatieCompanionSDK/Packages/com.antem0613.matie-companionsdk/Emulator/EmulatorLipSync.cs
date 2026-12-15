using Antem0613.MatieCoreSDK;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// 音声のないエミュレーターで、口の動きを見るための母音の並び。アプリは声を解析（uLipSync）して母音と大きさを出すが、
    /// エミュレーターは返事の文字から母音を決める（かな・ローマ字の母音。漢字などは A・O・I を順に当てる。句読点・「ん」・「っ」は口を閉じる）
    /// </summary>
    public static class EmulatorLipSync
    {
        const string A = "あぁかがさざただなはばぱまやゃらわゎ";
        const string I = "いぃきぎしじちぢにひびぴみり";
        const string U = "うぅくぐすずつづぬふぶぷむゆゅるゔ";
        const string E = "えぇけげせぜてでねへべぺめれ";
        const string O = "おぉこごそぞとどのほぼぽもよょろを";
        static readonly string[] Fallback = { CompanionLipSyncPhonemes.A, CompanionLipSyncPhonemes.O, CompanionLipSyncPhonemes.I };

        /// <summary>
        /// 文字の母音。previous は前の文字の母音（「ー」はそれを伸ばす）、index は漢字などに母音を当てる順番。口を閉じる文字は null
        /// </summary>
        public static string VowelOf(char c, string previous, int index)
        {
            //カタカナはひらがなにする
            if (c >= 'ァ' && c <= 'ヶ') c = (char)(c - 0x60);

            if (A.IndexOf(c) >= 0) return CompanionLipSyncPhonemes.A;
            if (I.IndexOf(c) >= 0) return CompanionLipSyncPhonemes.I;
            if (U.IndexOf(c) >= 0) return CompanionLipSyncPhonemes.U;
            if (E.IndexOf(c) >= 0) return CompanionLipSyncPhonemes.E;
            if (O.IndexOf(c) >= 0) return CompanionLipSyncPhonemes.O;
            if (c == 'ー' || c == '〜' || c == '～') return previous;

            switch (char.ToLowerInvariant(c))
            {
                case 'a': return CompanionLipSyncPhonemes.A;
                case 'i': return CompanionLipSyncPhonemes.I;
                case 'u': return CompanionLipSyncPhonemes.U;
                case 'e': return CompanionLipSyncPhonemes.E;
                case 'o': return CompanionLipSyncPhonemes.O;
            }

            //漢字（CJK 統合漢字）は 2 音くらいに当たるが、口の動きを見るだけなので 1 つにする
            if (c >= '一' && c <= '鿿') return Fallback[index % Fallback.Length];
            return null;
        }

        /// <summary>文の i 文字目の母音（前の文字から順に決める）</summary>
        public static string VowelAt(string text, int i)
        {
            if (string.IsNullOrEmpty(text) || i < 0 || i >= text.Length) return null;

            string previous = null;
            string current = null;
            for (int k = 0; k <= i; k++)
            {
                current = VowelOf(text[k], previous, k);
                previous = current;
            }
            return current;
        }
    }
}
