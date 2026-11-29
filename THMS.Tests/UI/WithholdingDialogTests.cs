using THMS.Data.Stores;
using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Household;
using THMS.Logic.Orchestrators;
using THMS.UI.WinForms.Controls;

namespace THMS.Tests.UI
{
    [TestFixture]
    public class WithholdingDialogTests
    {
        [Test]
        [Apartment(ApartmentState.STA)]
        public void Projection_ShowsTheBalanceAndSavingRecordsBothW4s()
        {
            var today = new DateTime(2026, 11, 28);
            var income = new IncomeOrchestrator(new InMemoryIncomeDataStore());
            var people = new HouseholdPersonOrchestrator(new InMemoryHouseholdPersonStore());
            var withholding = new WithholdingOrchestrator(new InMemoryWithholdingStore());
            var tim = new HouseholdPerson { Name = "Tim", BirthYear = 1980 };
            var alex = new HouseholdPerson { Name = "Alex", BirthYear = 1982 };
            people.Save(tim);
            people.Save(alex);
            income.Save(Slip(tim.Id, "Acme"));
            income.Save(Slip(alex.Id, "Northwind", 3_000m, 60_000m, 150m, 3_000m));

            using var dialog = new WithholdingDialog(income, people, withholding, () => today);
            dialog.Show();

            var balance = (NumericUpDown)dialog.Controls.Find("BalanceIfUnchanged", true).Single();
            var revised = (NumericUpDown)dialog.Controls.Find("BalanceIfRestOfYear", true).Single();
            var jobs = (DataGridView)dialog.Controls.Find("Jobs", true).Single();
            Assert.That(balance.Value, Is.GreaterThan(1000m));
            Assert.That(Math.Abs(revised.Value), Is.LessThan(1m));
            Assert.That(jobs.Rows.Count, Is.EqualTo(2));
            Assert.That(((TextBox)dialog.Controls.Find("Explanation", true).Single()).Text, Does.Contain("File now"));

            ((Button)dialog.Controls.Find("SaveRestOfYear", true).Single()).PerformClick();

            var forms = withholding.GetForms();
            Assert.That(forms, Has.Count.EqualTo(2));
            Assert.That(forms.Select(form => form.Employer), Is.EquivalentTo(new[] { "Acme", "Northwind" }));
            Assert.That(forms.All(form => form.FilingStatus == FilingStatus.MarriedFilingJointly), Is.True);
            Assert.That(forms.Single(form => form.Employer == "Acme").ExtraWithholding, Is.GreaterThan(0m));
            Assert.That(forms.All(form => form.EffectiveDate == today), Is.True);
            Assert.That(((Label)dialog.Controls.Find("SaveStatus", true).Single()).Text, Does.Contain("Saved 2"));
            Assert.That(((DataGridView)dialog.Controls.Find("Forms", true).Single()).Rows.Count, Is.EqualTo(2));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void AddW4_EmployerDropdownListsThatPersonAndClearsTheButton()
        {
            var income = new IncomeOrchestrator(new InMemoryIncomeDataStore());
            var people = new HouseholdPersonOrchestrator(new InMemoryHouseholdPersonStore());
            var withholding = new WithholdingOrchestrator(new InMemoryWithholdingStore());
            var tim = new HouseholdPerson { Name = "Tim", BirthYear = 1980 };
            var alex = new HouseholdPerson { Name = "Alex", BirthYear = 1982 };
            people.Save(tim);
            people.Save(alex);
            income.Save(Slip(tim.Id, "Acme"));
            income.Save(Slip(alex.Id, "Northwind"));

            using var dialog = new FormW4Dialog(withholding, people, null, people.GetAll(), income: income);
            dialog.Show();

            var person = (ComboBox)dialog.Controls.Find("Person", true).Single();
            person.SelectedItem = person.Items.Cast<HouseholdPerson>().Single(one => one.Name == "Tim");
            var employer = (ComboBox)dialog.Controls.Find("Employer", true).Single();
            Assert.That(employer.DropDownStyle, Is.EqualTo(ComboBoxStyle.DropDownList));
            Assert.That(employer.Items.Cast<object>().Select(item => item.ToString()), Is.EqualTo(new[] { "Acme" }));
            Assert.That(employer.SelectedItem?.ToString(), Is.EqualTo("Acme"));

            person.SelectedItem = person.Items.Cast<HouseholdPerson>().Single(one => one.Name == "Alex");
            Assert.That(employer.Items.Cast<object>().Select(item => item.ToString()), Is.EqualTo(new[] { "Northwind" }));

            var addPerson = dialog.Controls.Find("AddPerson", true).Single();
            var addBounds = addPerson.RectangleToScreen(addPerson.ClientRectangle);
            var employerBounds = employer.RectangleToScreen(employer.ClientRectangle);
            Assert.That(addBounds.IntersectsWith(employerBounds), Is.False);
            Assert.That(addPerson.Bottom, Is.LessThanOrEqualTo(addPerson.Parent!.ClientSize.Height));
            Assert.That(addPerson.Right, Is.LessThanOrEqualTo(addPerson.Parent.ClientSize.Width));

            var save = dialog.Controls.Find("Save", true).Single();
            var cancel = dialog.Controls.Find("Cancel", true).Single();
            var saveOnForm = dialog.RectangleToClient(save.RectangleToScreen(save.ClientRectangle));
            var cancelOnForm = dialog.RectangleToClient(cancel.RectangleToScreen(cancel.ClientRectangle));
            Assert.That(dialog.ClientSize.Width - Math.Max(saveOnForm.Right, cancelOnForm.Right), Is.GreaterThanOrEqualTo(28));
            Assert.That(dialog.ClientSize.Height - Math.Max(saveOnForm.Bottom, cancelOnForm.Bottom), Is.GreaterThanOrEqualTo(28));
            var notes = dialog.Controls.Find("Notes", true).Single();
            var notesOnForm = dialog.RectangleToClient(notes.RectangleToScreen(notes.ClientRectangle));
            Assert.That(Math.Min(saveOnForm.Top, cancelOnForm.Top) - notesOnForm.Bottom, Is.GreaterThanOrEqualTo(20));
            Assert.That(notes.Bottom, Is.LessThanOrEqualTo(notes.Parent!.ClientSize.Height));
            var between = saveOnForm.Right <= cancelOnForm.Left
                ? cancelOnForm.Left - saveOnForm.Right
                : saveOnForm.Left - cancelOnForm.Right;
            Assert.That(between, Is.GreaterThanOrEqualTo(12));
        }

        private static Payslip Slip(
            Guid person,
            string employer,
            decimal gross = 4_000m,
            decimal grossYearToDate = 80_000m,
            decimal federal = 200m,
            decimal federalYearToDate = 4_000m) => new()
        {
            PersonId = person,
            Employer = employer,
            PayDate = new DateTime(2026, 11, 13),
            Gross = gross,
            GrossYearToDate = grossYearToDate,
            FederalIncomeTax = federal,
            FederalIncomeTaxYearToDate = federalYearToDate
        };
    }
}
