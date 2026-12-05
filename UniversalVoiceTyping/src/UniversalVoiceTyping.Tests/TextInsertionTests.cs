using Microsoft.VisualStudio.TestTools.UnitTesting;
using UniversalVoiceTyping.App.Services;

namespace UniversalVoiceTyping.Tests
{
    [TestClass]
    public class TextInsertionTests
    {
        [TestMethod]
        public void NormalizeText_PreservesBengaliCombiningMarks()
        {
            const string bengali = "আমার সোনার বাংলা,\r\nআমি তোমায় ভালোবাসি।";
            string normalized = TextInsertionService.NormalizeTextForInsertion(bengali);
            Assert.AreEqual("আমার সোনার বাংলা,\nআমি তোমায় ভালোবাসি।", normalized);

            var units = TextInsertionService.BuildUtf16ScanUnits(normalized);
            Assert.AreEqual(normalized.Length, units.Count);
        }

        [TestMethod]
        public void NormalizeText_PreservesArabicAndUrduRtlText()
        {
            const string arabic = "مرحباً بكم في الكتابة الصوتية بدون إنترنت!";
            const string urdu = "السلام علیکم، میں آف لائن وائس ٹائپنگ استعمال کر رہا ہوں۔";
            const string mixed = "Test 123 — " + arabic + " / " + urdu;

            string normalized = TextInsertionService.NormalizeTextForInsertion(mixed);
            Assert.AreEqual(mixed, normalized);
            Assert.IsTrue(normalized.Contains("مرحباً"));
            Assert.IsTrue(normalized.Contains("علیکم"));
        }
    }
}
