using System.Text;
using NUnit.Framework;

namespace PanicOnBoard.Tests
{
    public class NameRulesTests
    {
        [Test]
        public void Clean_KeepsAnOrdinaryName()
        {
            Assert.AreEqual("Barbe-Mousse", NameRules.Clean("  Barbe-Mousse "));
            Assert.AreEqual("", NameRules.Clean(null));
            Assert.AreEqual("", NameRules.Clean("   "));
        }

        [Test]
        public void Clean_CutsLongNames()
        {
            Assert.AreEqual(NameRules.MaxLength, NameRules.Clean(new string('a', 40)).Length);
        }

        [Test]
        public void Clean_RemovesFormattingAndLineBreaks()
        {
            Assert.AreEqual("size=99Moi", NameRules.Clean("<size=99>Moi\n"));
        }

        [Test]
        public void Clean_AlwaysFitsOnTheNetwork()
        {
            foreach (string s in new[] { new string('é', 40), new string('海', 40), "aaa" + string.Concat(System.Linq.Enumerable.Repeat("\U0001F480", 20)) })
            {
                string clean = NameRules.Clean(s);
                Assert.LessOrEqual(Encoding.UTF8.GetByteCount(clean), NameRules.MaxBytes);
                Assert.LessOrEqual(clean.Length, NameRules.MaxLength);
                Assert.IsFalse(clean.Length > 0 && char.IsHighSurrogate(clean[clean.Length - 1]));
            }
        }
    }
}
