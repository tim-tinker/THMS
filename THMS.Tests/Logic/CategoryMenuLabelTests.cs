using THMS.UI.WinForms.Controls;

namespace THMS.Tests.Logic
{
    [TestFixture]
    public class CategoryMenuLabelTests
    {
        [Test]
        public void MenuLabel_KeepsAnAmpersandVisible()
        {
            Assert.That(CategoryTreeUi.MenuLabel("Gas & Fuel"), Is.EqualTo("Gas && Fuel"));
            Assert.That(CategoryTreeUi.MenuLabel("Groceries"), Is.EqualTo("Groceries"));
        }
    }
}
