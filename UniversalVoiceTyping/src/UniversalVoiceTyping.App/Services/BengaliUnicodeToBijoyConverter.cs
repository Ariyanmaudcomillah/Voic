using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UniversalVoiceTyping.App.Services
{
    /// <summary>
    /// Converts standard Bengali Unicode text into legacy Bijoy ANSI (SutonnyMJ) encoding
    /// with full pre-kar reordering, Ref placement, compound vowel splitting, and conjunct support.
    /// </summary>
    public static class BengaliUnicodeToBijoyConverter
    {
        private const char Halant = '\u09CD';
        private const char Ra = '\u09B0';
        private const char Zwnj = '\u200C';
        private const char Zwj = '\u200D';
        private const char RaZwnjYaToken = '\uE001';

        private static readonly string[] OrderedKeys;
        private static readonly Dictionary<string, string> Map = BuildMap(out OrderedKeys);

        public static string Convert(string unicodeText)
        {
            if (string.IsNullOrEmpty(unicodeText))
            {
                return unicodeText ?? string.Empty;
            }

            // 1. Normalize decomposed Nukta consonants & compound vowel signs (ো, ৌ)
            string text = NormalizeUnicodeForBijoy(unicodeText);

            // Protect র + ZWNJ/ZWJ + ্ + য ("র‌্য") before Ref reordering
            text = text.Replace("\u09B0\u200C\u09CD\u09AF", RaZwnjYaToken.ToString());
            text = text.Replace("\u09B0\u200D\u09CD\u09AF", RaZwnjYaToken.ToString());

            // 2. Reorder pre-base vowel signs (ি, ে, ৈ) and Ref (র্) into SutonnyMJ visual order
            text = RearrangeForBijoy(text);

            // 3. Greedy longest-match substitution to SutonnyMJ ANSI characters
            var sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                if (text[i] == Zwnj || text[i] == Zwj)
                {
                    i++;
                    continue;
                }

                bool matched = false;
                for (int k = 0; k < OrderedKeys.Length; k++)
                {
                    string key = OrderedKeys[k];
                    if (i + key.Length <= text.Length &&
                        string.CompareOrdinal(text, i, key, 0, key.Length) == 0)
                    {
                        sb.Append(Map[key]);
                        i += key.Length;
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    sb.Append(text[i]);
                    i++;
                }
            }

            return sb.ToString();
        }

        private static string NormalizeUnicodeForBijoy(string input)
        {
            var sb = new StringBuilder(input.Length + 16);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                char next = i + 1 < input.Length ? input[i + 1] : '\0';

                // Combine Nukta sequences
                if (next == '\u09BC')
                {
                    if (ch == '\u09A1') { sb.Append('\u09DC'); i++; continue; } // ড + ় -> ড়
                    if (ch == '\u09A2') { sb.Append('\u09DD'); i++; continue; } // ঢ + ় -> ঢ়
                    if (ch == '\u09AF') { sb.Append('\u09DF'); i++; continue; } // য + ় -> য়
                }

                // Split compound vowel signs ো (ে + া) and ৌ (ে + ৗ)
                if (ch == '\u09CB')
                {
                    sb.Append('\u09C7').Append('\u09BE');
                    continue;
                }
                if (ch == '\u09CC')
                {
                    sb.Append('\u09C7').Append('\u09D7');
                    continue;
                }

                // Normalize ে + া or ে + ৗ already fine
                sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string RearrangeForBijoy(string input)
        {
            var chars = new List<char>(input);

            // Pass 1: Move Pre-base Kars (ি \u09BF, ে \u09C7, ৈ \u09C8) before their consonant cluster
            int minPreBoundary = 0;
            for (int i = 0; i < chars.Count; i++)
            {
                if (!IsPreKar(chars[i]))
                {
                    continue;
                }

                int j = i - 1;
                if (j >= minPreBoundary && IsConsonant(chars[j]))
                {
                    while (j - 2 >= minPreBoundary && chars[j - 1] == Halant && IsConsonant(chars[j - 2]))
                    {
                        j -= 2;
                    }

                    char kar = chars[i];
                    chars.RemoveAt(i);
                    chars.Insert(j, kar);
                    minPreBoundary = i + 1;
                }
            }

            // Pass 2: Move Ref (র্ = র + ্ before a consonant, not preceded by Halant) after the consonant cluster
            for (int i = 0; i < chars.Count - 2; i++)
            {
                if (chars[i] == Ra && chars[i + 1] == Halant)
                {
                    bool precededByHalant = i > 0 && chars[i - 1] == Halant;
                    if (precededByHalant || !IsConsonant(chars[i + 2]))
                    {
                        continue;
                    }

                    int clusterEnd = i + 2;
                    while (clusterEnd + 2 < chars.Count &&
                           chars[clusterEnd + 1] == Halant &&
                           IsConsonant(chars[clusterEnd + 2]))
                    {
                        clusterEnd += 2;
                    }

                    // Remove ('র', Halant) from i..i+1 and place right after clusterEnd
                    chars.RemoveRange(i, 2);
                    int insertAt = clusterEnd - 1; // shifted left by 2, then +1 -> clusterEnd - 1
                    chars.Insert(insertAt, Ra);
                    chars.Insert(insertAt + 1, Halant);
                    i = insertAt + 1;
                }
            }

            return new string(chars.ToArray());
        }

        private static bool IsPreKar(char c)
        {
            return c == '\u09BF' || c == '\u09C7' || c == '\u09C8';
        }

        private static bool IsConsonant(char c)
        {
            return (c >= '\u0995' && c <= '\u09B9') || // ক..হ
                   c == '\u09DC' || // ড়
                   c == '\u09DD' || // ঢ়
                   c == '\u09DF';   // য়
        }

        private static Dictionary<string, string> BuildMap(out string[] orderedKeys)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // Punctuation & Quotes
                ["।"] = "|",
                ["‘"] = "\u2018",
                ["’"] = "\u2019",
                ["“"] = "\u201C",
                ["”"] = "\u201D",
                ["—"] = "-",

                // Protected র‌্য token
                [RaZwnjYaToken.ToString()] = "i\u00A8",

                // Complex multi-consonant / special ligatures
                ["্র্য"] = "\u00AA\u00A8",
                ["ম্প্র"] = "\u00A4c\u00D6",
                ["ক্ষ্ম"] = "\u00B2",
                ["ক্ষ্ণ"] = "\u00B2",
                ["ঙ্ক্ষ"] = "\u2022\u00B6",
                ["চ্ছ্ব"] = "\u201DQ\u00A1",
                ["জ্জ্ব"] = "\u00BE\u00A1",
                ["ত্ত্ব"] = "\u00CB\u00A1",
                ["ন্ত্ব"] = "\u0161\u2014\u00A1",
                ["ন্ত্র"] = "\u0161\u00BF",
                ["স্ত্র"] = "\u00AF\u00BF",
                ["স্ক্র"] = "\u00AF\u0152",
                ["ষ্ক্র"] = "\u00AE\u0152",
                ["ম্ভ্র"] = "\u00A4\u00A3",
                ["ন্দ্ব"] = "\u203A\u00D8",
                ["গ্রু"] = "M\u00AAy",
                ["দ্রু"] = "`\u00AA\u201C",
                ["ন্তু"] = "\u0161\u2018",
                ["স্তু"] = "\u00AF\u2018",

                // Standard 2-char conjuncts & fused consonant+kar glyphs in SutonnyMJ
                ["ক্ক"] = "\u00B0",
                ["ক্ট"] = "\u00B1",
                ["ক্ত"] = "\u00B3",
                ["ক্ব"] = "K\u00A1",
                ["ক্র"] = "\u00B5",
                ["ক্ল"] = "K\u00AC",
                ["ক্ষ"] = "\u00B6",
                ["ক্স"] = "\u00B7",
                ["গু"] = "\u00B8",
                ["গ্ধ"] = "\u00BB",
                ["গ্ন"] = "M\u0153",
                ["গ্ম"] = "M\u00A5",
                ["গ্ল"] = "M\u00AD",
                ["গ্র"] = "M\u00AA",
                ["ঙ্ক"] = "\u00BC",
                ["ঙ্খ"] = "\u2022L",
                ["ঙ্গ"] = "\u00BD",
                ["ঙ্ঘ"] = "\u2022N",
                ["চ্চ"] = "\u201DP",
                ["চ্ছ"] = "\u201DQ",
                ["চ্ঞ"] = "\u201DT",
                ["জ্জ"] = "\u00BE",
                ["জ্ঝ"] = "\u00C0",
                ["জ্ঞ"] = "\u00C1",
                ["জ্ব"] = "R\u00A1",
                ["ঞ্চ"] = "\u00C2",
                ["ঞ্ছ"] = "\u00C3",
                ["ঞ্জ"] = "\u00C4",
                ["ঞ্ঝ"] = "\u00C5",
                ["ট্ট"] = "\u00C6",
                ["ট্ব"] = "U\u00A1",
                ["ট্ম"] = "U\u00A5",
                ["ড্ড"] = "\u00C7",
                ["ণ্ট"] = "\u00C8",
                ["ণ্ঠ"] = "\u00C9",
                ["ণ্ড"] = "\u00CA",
                ["ণ্ব"] = "Y^",
                ["ত্ত"] = "\u00CB",
                ["ত্থ"] = "\u00CC",
                ["ত্ন"] = "Z\u0153",
                ["ত্ম"] = "Z\u00A5",
                ["ত্ব"] = "Z\u00A1",
                ["ত্র"] = "\u00CE",
                ["থ্ব"] = "_\u00A1",
                ["দ্গ"] = "\u02DCM",
                ["দ্ঘ"] = "\u02DCN",
                ["দ্দ"] = "\u00CF",
                ["দ্ধ"] = "\u00D7",
                ["দ্ব"] = "\u00D8",
                ["দ্ভ"] = "\u2122\u00A2",
                ["দ্ম"] = "\u00D9",
                ["দ্র"] = "`\u00AA",
                ["ধ্ব"] = "a\u0178",
                ["ধ্ম"] = "a\u00A5",
                ["ধ্র"] = "a\u00AA",
                ["ন্ট"] = "\u203AU",
                ["ন্ঠ"] = "\u00DA",
                ["ন্ড"] = "\u00DB",
                ["ণ্ড"] = "\u00CA",
                ["ন্ত"] = "\u0161\u2014",
                ["ন্থ"] = "\u0161\u2019",
                ["ন্দ"] = "\u203A`",
                ["ন্ধ"] = "\u00DC",
                ["ন্ন"] = "b\u0153",
                ["ন্ব"] = "\u0161^",
                ["ন্ম"] = "b\u00A5",
                ["ন্স"] = "\u00DD",
                ["প্ট"] = "\u00DE",
                ["প্ত"] = "\u00DF",
                ["প্ন"] = "c\u0153",
                ["প্প"] = "\u00E0",
                ["প্র"] = "c\u00D6",
                ["প্ল"] = "c\u00F8",
                ["প্স"] = "\u00E1",
                ["ফ্র"] = "d\u00D6",
                ["ফ্ল"] = "d\u00AC",
                ["ব্জ"] = "\u00E2",
                ["ব্দ"] = "\u00E3",
                ["ব্ধ"] = "\u00E4",
                ["ব্ব"] = "e\u0178",
                ["ব্র"] = "e\u00AA",
                ["ব্ল"] = "e\u00AD",
                ["ভ্র"] = "\u00E5",
                ["ম্ন"] = "g\u0153",
                ["ম্প"] = "\u00A4\u00FA",
                ["ম্ফ"] = "\u00E7",
                ["ম্ব"] = "\u00A4^",
                ["ম্ভ"] = "\u00A4\u00A2",
                ["ম্ম"] = "\u00A4\u00A7",
                ["ম্র"] = "g\u00D6",
                ["ম্ল"] = "\u00A4\u00AD",
                ["রু"] = "i\u201C",
                ["রূ"] = "i\u0192",
                ["ল্ক"] = "\u00E9",
                ["ল্গ"] = "\u00EA",
                ["ল্ট"] = "\u00EB",
                ["ল্ড"] = "\u00EC",
                ["ল্প"] = "\u00ED",
                ["ল্ফ"] = "\u00EE",
                ["ল্ব"] = "j\u00A6",
                ["ল্ম"] = "j\u00A5",
                ["ল্ল"] = "j\u00F8",
                ["শু"] = "\u00EF",
                ["শ্চ"] = "\u00F0",
                ["শ্ন"] = "k\u0153",
                ["শ্ব"] = "k\u00A6",
                ["শ্ম"] = "k\u00A5",
                ["শ্র"] = "k\u00AA",
                ["শ্ল"] = "k\u00AD",
                ["ষ্ক"] = "\u00AE\u2039",
                ["ষ্ট"] = "\u00F3",
                ["ষ্ঠ"] = "\u00F4",
                ["ষ্ণ"] = "\u00F2",
                ["ষ্প"] = "\u00AE\u00FA",
                ["ষ্ফ"] = "\u00F5",
                ["ষ্ম"] = "\u00AE\u00A7",
                ["স্ক"] = "\u00AF\u2039",
                ["স্ট"] = "\u00F7",
                ["স্খ"] = "\u00F6",
                ["স্ত"] = "\u00AF\u00CD",
                ["স্থ"] = "\u00AF\u2019",
                ["স্ন"] = "m\u0153",
                ["স্প"] = "\u00AF\u00FA",
                ["স্ফ"] = "\u00F9",
                ["স্ব"] = "\u00AF^",
                ["স্ম"] = "\u00AF\u00A7",
                ["স্র"] = "m\u00AA",
                ["স্ল"] = "\u00AF\u00AD",
                ["হু"] = "\u00FB",
                ["হৃ"] = "\u00FC",
                ["হ্ণ"] = "n\u00E8",
                ["হ্ব"] = "n\u0178",
                ["হ্ন"] = "\u00FD",
                ["হ্ম"] = "\u00FE",
                ["হ্ল"] = "n\u00AC",

                // Ref (reordered after cluster), Rophola fallback, Jophola, Halant
                ["র্"] = "\u00A9",
                ["্র"] = "\u00D6",
                ["্য"] = "\u00A8",
                ["্"] = "&",

                // Independent Vowels
                ["আ"] = "Av",
                ["অ"] = "A",
                ["ই"] = "B",
                ["ঈ"] = "C",
                ["উ"] = "D",
                ["ঊ"] = "E",
                ["ঋ"] = "F",
                ["এ"] = "G",
                ["ঐ"] = "H",
                ["ও"] = "I",
                ["ঔ"] = "J",

                // Consonants
                ["ক"] = "K",
                ["খ"] = "L",
                ["গ"] = "M",
                ["ঘ"] = "N",
                ["ঙ"] = "O",
                ["চ"] = "P",
                ["ছ"] = "Q",
                ["জ"] = "R",
                ["ঝ"] = "S",
                ["ঞ"] = "T",
                ["ট"] = "U",
                ["ঠ"] = "V",
                ["ড"] = "W",
                ["ঢ"] = "X",
                ["ণ"] = "Y",
                ["ত"] = "Z",
                ["থ"] = "_",
                ["দ"] = "`",
                ["ধ"] = "a",
                ["ন"] = "b",
                ["প"] = "c",
                ["ফ"] = "d",
                ["ব"] = "e",
                ["ভ"] = "f",
                ["ম"] = "g",
                ["য"] = "h",
                ["র"] = "i",
                ["ল"] = "j",
                ["শ"] = "k",
                ["ষ"] = "l",
                ["স"] = "m",
                ["হ"] = "n",
                ["ড়"] = "o",
                ["ঢ়"] = "p",
                ["ঢ়"] = "p",
                ["য়"] = "q",
                ["ৎ"] = "r",

                // Bengali Digits
                ["০"] = "0",
                ["১"] = "1",
                ["২"] = "2",
                ["৩"] = "3",
                ["৪"] = "4",
                ["৫"] = "5",
                ["৬"] = "6",
                ["৭"] = "7",
                ["৮"] = "8",
                ["৯"] = "9",

                // Dependent Vowel Signs (Kars) & Modifiers
                ["া"] = "v",
                ["ি"] = "w",
                ["ী"] = "x",
                ["ু"] = "y",
                ["ূ"] = "~",
                ["ৃ"] = "\u2026",
                ["ে"] = "\u2021",
                ["ৈ"] = "\u2030",
                ["ৗ"] = "\u0160",
                ["ং"] = "s",
                ["ঃ"] = "t",
                ["ঁ"] = "u",
            };

            orderedKeys = dict.Keys
                .OrderByDescending(k => k.Length)
                .ThenBy(k => k, StringComparer.Ordinal)
                .ToArray();

            return dict;
        }
    }
}
