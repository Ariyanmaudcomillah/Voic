using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalVoiceTyping.App.Services;

namespace UniversalVoiceTyping.Tests
{
    [TestClass]
    public class BijoyConverterTests
    {
        [TestMethod]
        public void Convert_HandlesBasicWordsAndPreKars()
        {
            Assert.AreEqual("Avwg evsjvq Mvb MvB", BengaliUnicodeToBijoyConverter.Convert("আমি বাংলায় গান গাই"));
            Assert.AreEqual("evsjv\u2021`k", BengaliUnicodeToBijoyConverter.Convert("বাংলাদেশ"));
            Assert.AreEqual("\u2021Kv_vq", BengaliUnicodeToBijoyConverter.Convert("কোথায়"));
            Assert.AreEqual("\u2021b\u0160Kv", BengaliUnicodeToBijoyConverter.Convert("নৌকা"));
        }

        [TestMethod]
        public void Convert_HandlesRefAndConjunctsCorrectly()
        {
            Assert.AreEqual("Kg\u00A9", BengaliUnicodeToBijoyConverter.Convert("কর্ম"));
            Assert.AreEqual("eZ\u00A9gvb", BengaliUnicodeToBijoyConverter.Convert("বর্তমান"));
            Assert.AreEqual("c\u00D6_g", BengaliUnicodeToBijoyConverter.Convert("প্রথম"));
            Assert.AreEqual("we\u00C1vb", BengaliUnicodeToBijoyConverter.Convert("বিজ্ঞান"));
        }

        [TestMethod]
        public void Convert_HandlesDigitsPunctuationAndMixedText()
        {
            Assert.AreEqual("1234567890|", BengaliUnicodeToBijoyConverter.Convert("১২৩৪৫৬৭৮৯০।"));
            Assert.AreEqual("Avwg MS Word e\u00A8envi KiwQ|", BengaliUnicodeToBijoyConverter.Convert("আমি MS Word ব্যবহার করছি।"));
            Assert.AreEqual(string.Empty, BengaliUnicodeToBijoyConverter.Convert(string.Empty));
        }

        [TestMethod]
        public void CleanRecognizedText_FiltersWhisperSilenceAndBengaliRepetitionArtifacts()
        {
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("[BLANK_AUDIO]"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("  (silence) ... "));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("ঁঁঁঁঁঁঁ\uFFFD"));
            Assert.AreEqual(string.Empty, DictationCoordinator.CleanRecognizedText("ঁংঃ"));
            Assert.AreEqual("আমি বাংলায় বলছি", DictationCoordinator.CleanRecognizedText("আমি [Music] বাংলায় বলছি"));
            Assert.AreEqual("আমি বাংলায় কথা বলছি", DictationCoordinator.CleanRecognizedText("আমি বাংলায় কথা বলছি\uFFFD"));
        }
    }
}
