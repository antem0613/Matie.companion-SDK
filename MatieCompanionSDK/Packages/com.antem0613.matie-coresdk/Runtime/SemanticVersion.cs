using System;
using System.Globalization;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// semver の版（major.minor.patch と、任意のプレリリース）。ビルドメタデータ（+ 以降）は比較に使わない。
    /// </summary>
    public readonly struct SemanticVersion : IComparable<SemanticVersion>
    {
        public readonly int Major;
        public readonly int Minor;
        public readonly int Patch;
        /// <summary>プレリリース（- の後ろ。なければ空）。プレリリースのある版は、ない版より前になる。</summary>
        public readonly string Prerelease;

        public SemanticVersion(int major, int minor, int patch, string prerelease = "")
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            Prerelease = prerelease ?? string.Empty;
        }

        /// <summary>"1.2.3" / "1.2.3-beta.1" / "1.2.3+build" を読む。数字の部分は 3 つとも必要。</summary>
        public static bool TryParse(string text, out SemanticVersion version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string value = text.Trim();
            int plus = value.IndexOf('+');
            if (plus >= 0)
            {
                value = value.Substring(0, plus);
            }

            string prerelease = string.Empty;
            int dash = value.IndexOf('-');
            if (dash >= 0)
            {
                prerelease = value.Substring(dash + 1);
                value = value.Substring(0, dash);
                if (prerelease.Length == 0)
                {
                    return false;
                }
            }

            string[] parts = value.Split('.');
            if (parts.Length != 3
                || !TryParsePart(parts[0], out int major)
                || !TryParsePart(parts[1], out int minor)
                || !TryParsePart(parts[2], out int patch))
            {
                return false;
            }

            version = new SemanticVersion(major, minor, patch, prerelease);
            return true;
        }

        private static bool TryParsePart(string part, out int value)
        {
            value = 0;
            if (part.Length == 0 || (part.Length > 1 && part[0] == '0'))
            {
                return false;
            }

            foreach (char ch in part)
            {
                if (ch < '0' || ch > '9')
                {
                    return false;
                }
            }

            return int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        public int CompareTo(SemanticVersion other)
        {
            int result = Major.CompareTo(other.Major);
            if (result != 0) return result;
            result = Minor.CompareTo(other.Minor);
            if (result != 0) return result;
            result = Patch.CompareTo(other.Patch);
            if (result != 0) return result;

            bool hasPre = Prerelease.Length > 0;
            bool otherHasPre = other.Prerelease.Length > 0;
            if (hasPre != otherHasPre)
            {
                return hasPre ? -1 : 1;
            }

            return string.CompareOrdinal(Prerelease, other.Prerelease);
        }

        public override string ToString()
        {
            string core = $"{Major}.{Minor}.{Patch}";
            return Prerelease.Length > 0 ? core + "-" + Prerelease : core;
        }
    }

    /// <summary>
    /// 版の範囲（例: ">=1.0.0 &lt;2.0.0"）。空白で区切った条件をすべて満たすときに範囲内とする。
    /// 条件は >=, &lt;=, >, &lt;, = のいずれかと版。記号のない版は = と同じ。
    /// </summary>
    public static class VersionRange
    {
        /// <summary>範囲の書き方が正しいか。</summary>
        public static bool IsValid(string range)
        {
            return TryEvaluate(range, new SemanticVersion(0, 0, 0), out _);
        }

        /// <summary>version が range の中にあるか。range か version が読めなければ false。</summary>
        public static bool Satisfies(string range, string version)
        {
            return SemanticVersion.TryParse(version, out var parsed) && TryEvaluate(range, parsed, out bool result) && result;
        }

        private static bool TryEvaluate(string range, SemanticVersion version, out bool result)
        {
            result = false;
            if (string.IsNullOrWhiteSpace(range))
            {
                return false;
            }

            bool all = true;
            foreach (string token in range.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string op = token.StartsWith(">=", StringComparison.Ordinal) || token.StartsWith("<=", StringComparison.Ordinal)
                    ? token.Substring(0, 2)
                    : token.StartsWith(">", StringComparison.Ordinal) || token.StartsWith("<", StringComparison.Ordinal) || token.StartsWith("=", StringComparison.Ordinal)
                        ? token.Substring(0, 1)
                        : "=";
                string versionText = token.StartsWith(op, StringComparison.Ordinal) ? token.Substring(op.Length) : token;
                if (!SemanticVersion.TryParse(versionText, out var bound))
                {
                    return false;
                }

                int compare = version.CompareTo(bound);
                bool ok = op switch
                {
                    ">=" => compare >= 0,
                    "<=" => compare <= 0,
                    ">" => compare > 0,
                    "<" => compare < 0,
                    _ => compare == 0,
                };
                all &= ok;
            }

            result = all;
            return true;
        }
    }
}
