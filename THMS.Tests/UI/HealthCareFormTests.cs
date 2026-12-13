using System.Reflection;
using THMS.Data.Stores;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.HealthCare;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.HealthCare;
using THMS.UI;
using THMS.UI.WinForms;
using THMS.UI.WinForms.Controls;

namespace THMS.Tests.UI
{
    [TestFixture]
    public class HealthCareFormTests
    {
        [Test]
        [Apartment(ApartmentState.STA)]
        public void HealthCareForm_ShowsTheWorkflowOnOneScreen()
        {
            using var form = new HealthCareForm();
            form.CreateControl();

            var tabs = All(form).OfType<TabControl>().Single();
            Assert.That(tabs.TabPages.Cast<TabPage>().Select(page => page.Text), Is.EqualTo(new[]
            {
                "Activities",
                "Unattached Claims",
                "Reimbursements"
            }));
            var text = string.Join("\n", All(form).Select(control => control.Text));
            Assert.That(text, Does.Contain("Uncovered expenses"));
            Assert.That(text, Does.Contain("Find payment"));
            Assert.That(text, Does.Not.Contain("Link to activity"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Activities"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Unattached Claims"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Reimbursements"));
            Assert.That(All(form).OfType<DataGridView>().Select(grid => grid.Name), Is.EquivalentTo(new[]
            {
                "Activities",
                "ActivityClaims",
                "ActivityPayments",
                "UncoveredExpenses",
                "UnattachedClaims",
                "ReimbursementQueue"
            }));
            Assert.That(All(form).OfType<SplitContainer>().Select(split => split.Name), Is.EquivalentTo(new[]
            {
                "BandSplit",
                "ClaimSplit",
                "PaymentSplit"
            }));
            Assert.That(All(form).OfType<SplitContainer>().Where(split => split.Orientation == Orientation.Horizontal).Select(split => split.Name),
                Is.EqualTo(new[] { "BandSplit" }));

            form.ClientSize = new Size(1280, 800);
            form.Show();
            try
            {
                foreach (TabPage page in tabs.TabPages)
                {
                    tabs.SelectedTab = page;
                    form.PerformLayout();
                    var notes = All(page).OfType<Label>()
                        .Where(label => !label.Font.Bold && label.Text.Length > 0)
                        .ToList();
                    Assert.That(notes, Is.Not.Empty, page.Text);
                    Assert.That(notes.All(note => note.ClientSize.Width > 40), Is.True, page.Text);
                    foreach (var note in notes)
                    {
                        var width = note.ClientSize.Width - note.Padding.Horizontal;
                        var needed = TextRenderer.MeasureText(
                            note.Text,
                            note.Font,
                            new Size(width, int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + note.Padding.Vertical;
                        Assert.That(note.Height, Is.GreaterThanOrEqualTo(needed), note.Text);
                    }
                }

                tabs.SelectedIndex = 0;
                form.PerformLayout();
                foreach (var grid in All(form).OfType<DataGridView>())
                {
                    var font = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
                    foreach (DataGridViewColumn column in grid.Columns)
                    {
                        var textWidth = TextRenderer.MeasureText(
                            column.HeaderText,
                            font,
                            Size.Empty,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                        Assert.That(column.MinimumWidth, Is.GreaterThanOrEqualTo(textWidth), $"{grid.Name} {column.HeaderText}");
                    }
                }

                foreach (var title in new[] { "Claims", "Payments", "Uncovered expenses" })
                {
                    var heading = All(form).OfType<Label>().Single(label => label.Text == title);
                    Assert.That(heading.Height, Is.GreaterThanOrEqualTo(heading.Font.Height + heading.Padding.Vertical), title);
                    var below = heading.Parent!.Controls.Cast<Control>()
                        .Where(control => control != heading && control.Top >= heading.Top)
                        .OrderBy(control => control.Top)
                        .First();
                    Assert.That(below.Top, Is.GreaterThanOrEqualTo(heading.Bottom - 1), title);
                }
            }
            finally
            {
                form.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void LinkToActivity_StartsNearTheClaimAndWidens()
        {
            var near = Guid.NewGuid();
            var farther = Guid.NewGuid();
            var claim = new CareClaim
            {
                ServiceDate = new DateTime(2026, 4, 10),
                Patient = "Julia TINKER",
                Provider = "Felicia Jordan",
                Billed = 679m,
                PatientResponsibility = 180m
            };
            using var dialog = new CareLinkActivityDialog(claim,
            [
                new CareActivityRow { Id = near, Date = new DateTime(2026, 4, 8), Person = "Julia", Kind = "Medical", Description = "Visit" },
                new CareActivityRow { Id = farther, Date = new DateTime(2026, 4, 18), Person = "Tim", Kind = "Dental", Description = "Crown" }
            ]);
            dialog.Show();
            try
            {
                var grid = All(dialog).OfType<DataGridView>().Single();
                Assert.That(grid.Rows.Cast<DataGridViewRow>().Select(row => ((CareActivityRow)row.DataBoundItem!).Id), Is.EqualTo(new[] { near }));
                Assert.That(All(dialog).OfType<Label>().Single(label => label.Name == "Range").Text, Does.Contain("5 days"));

                All(dialog).OfType<Button>().Single(button => button.Name == "ShowMore").PerformClick();
                Assert.That(grid.Rows.Cast<DataGridViewRow>().Select(row => ((CareActivityRow)row.DataBoundItem!).Id), Is.EqualTo(new[] { near, farther }));

                var fartherRow = grid.Rows.Cast<DataGridViewRow>().Single(row => ((CareActivityRow)row.DataBoundItem!).Id == farther);
                grid.CurrentCell = fartherRow.Cells[0];
                All(dialog).OfType<Button>().Single(button => button.Name == "Link").PerformClick();
                Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));
                Assert.That(dialog.ActivityId, Is.EqualTo(farther));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void FindPayment_AsksForADateRangeAndOptionalAccount()
        {
            var hsa = new BankAccount { Name = "HSA", Institution = "Fidelity", AccountNumber = "1" };
            var calls = new List<(DateTime From, DateTime Through, Guid? AccountId)>();
            CareTransactionSearch search = (from, through, accountId) =>
            {
                calls.Add((from, through, accountId));
                return
                [
                    new CareTransactionChoice
                    {
                        TransactionId = Guid.NewGuid(),
                        AccountId = accountId ?? Guid.NewGuid(),
                        Date = from,
                        Account = "Card",
                        Description = "Clinic",
                        Amount = -40m
                    }
                ];
            };
            var fromDate = new DateTime(2026, 4, 1);
            var throughDate = new DateTime(2026, 4, 30);
            using var dialog = new CareTransactionDialog(search, fromDate, throughDate, [hsa], canLink: true);

            Assert.That(calls, Is.EqualTo(new[] { (fromDate, throughDate, (Guid?)null) }));
            Assert.That(dialog.Controls.Find("From", true).OfType<DateTimePicker>().Single().Value.Date, Is.EqualTo(fromDate));
            Assert.That(dialog.Controls.Find("Through", true).OfType<DateTimePicker>().Single().Value.Date, Is.EqualTo(throughDate));

            var account = dialog.Controls.Find("Account", true).OfType<ComboBox>().Single();
            Assert.That(account.Items[0], Is.EqualTo("Any account"));
            account.SelectedIndex = 1;
            dialog.Show();
            try
            {
                dialog.Controls.Find("Find", true).OfType<Button>().Single().PerformClick();
                Assert.That(calls[1], Is.EqualTo((fromDate, throughDate, (Guid?)hsa.Id)));

                Assert.That(dialog.FormBorderStyle, Is.EqualTo(FormBorderStyle.Sizable));
                var searchLabel = dialog.Controls.Find("SearchLabel", true).OfType<Label>().Single();
                var searchText = TextRenderer.MeasureText(
                    "Search",
                    searchLabel.Font,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                Assert.That(searchLabel.ClientSize.Width, Is.GreaterThanOrEqualTo(searchText));
            Assert.That(searchLabel.Height, Is.LessThanOrEqualTo(searchLabel.Font.Height + 6));
                var searchRow = dialog.Controls.Find("SearchRow", true).OfType<TableLayoutPanel>().Single();
                Assert.That(searchRow.Height, Is.GreaterThanOrEqualTo(searchLabel.Height + searchRow.Padding.Vertical));
                var filters = dialog.Controls.Find("PaymentFilters", true).OfType<TableLayoutPanel>().Single();
                var fromPicker = dialog.Controls.Find("From", true).OfType<DateTimePicker>().Single();
                Assert.That(filters.Height, Is.GreaterThanOrEqualTo(fromPicker.Height + filters.Padding.Vertical));
                Assert.That(fromPicker.Width, Is.GreaterThanOrEqualTo(TextRenderer.MeasureText("12/30/2026", fromPicker.Font).Width));
            var throughLabel = filters.Controls.OfType<Label>().Single(label => label.Text == "Through");
            var fromLabel = filters.Controls.OfType<Label>().Single(label => label.Text == "From");
            var throughPicker = dialog.Controls.Find("Through", true).OfType<DateTimePicker>().Single();
            var centers = new Control[] { fromLabel, fromPicker, throughLabel, throughPicker, account }
                .Select(control => control.Top + control.Height / 2)
                .ToList();
            Assert.That(centers.Max() - centers.Min(), Is.LessThanOrEqualTo(2));

                var grid = dialog.Controls.Find("Transactions", true).OfType<DataGridView>().Single();
                var description = grid.Columns[nameof(CareTransactionChoice.Description)]!;
                dialog.ClientSize = new Size(900, 560);
                dialog.PerformLayout();
                var descriptionWidth = description.Width;
                dialog.ClientSize = new Size(1140, 560);
                dialog.PerformLayout();
                Assert.That(description.Width, Is.GreaterThan(descriptionWidth));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void AddActivityDialog_ShowsDescriptionAndGrows()
        {
            using var dialog = new CareActivityDialog(null, []);
            dialog.Show();
            try
            {
                dialog.ClientSize = new Size(720, 360);
                dialog.PerformLayout();

                Assert.That(dialog.FormBorderStyle, Is.EqualTo(FormBorderStyle.Sizable));
                var label = All(dialog).OfType<Label>().Single(item => item.Text == "Description");
                var textWidth = TextRenderer.MeasureText(
                    "Description",
                    label.Font,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                Assert.That(label.ClientSize.Width, Is.GreaterThanOrEqualTo(textWidth));

                var box = All(dialog).OfType<TextBox>().Single(item => item.Name == "Description");
                var width = box.Width;
                var height = box.Height;
                dialog.ClientSize = new Size(dialog.ClientSize.Width + 180, dialog.ClientSize.Height + 80);
                dialog.PerformLayout();
                Assert.That(box.Width, Is.GreaterThan(width));
                Assert.That(box.Height, Is.GreaterThan(height));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void Grids_DefaultToDateAscendingAndSortWhenAHeaderIsClicked()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            care.SaveActivity(new CareActivity
            {
                PersonName = "Julia",
                OccurredOn = new DateTime(2026, 3, 2),
                Kind = CareActivityKind.Medical,
                Description = "Later"
            });
            care.SaveActivity(new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 1, 5),
                Kind = CareActivityKind.Dental,
                Description = "Earlier"
            });
            store.SaveClaim(new CareClaim
            {
                ServiceDate = new DateTime(2026, 11, 30),
                Patient = "Timothy TINKER",
                Provider = "NLUC",
                Status = "Processed",
                Billed = 250m
            });
            store.SaveClaim(new CareClaim
            {
                ServiceDate = new DateTime(2026, 9, 16),
                Patient = "Timothy TINKER",
                Provider = "Start Hearing",
                Status = "Processed",
                Billed = 2998m
            });

            using var form = new HealthCareForm(
                care,
                new TransactionOrchestrator(),
                new AccountOrchestrator(),
                new HouseholdPersonOrchestrator());
            form.Show();
            try
            {
                foreach (var grid in All(form).OfType<DataGridView>())
                {
                    Assert.That(grid.Columns.Cast<DataGridViewColumn>().All(column => column.SortMode == DataGridViewColumnSortMode.Automatic), Is.True, grid.Name);
                }

                var activities = All(form).OfType<DataGridView>().Single(grid => grid.Name == "Activities");
                Assert.That(activities.Columns["Date"]!.HeaderCell.SortGlyphDirection, Is.EqualTo(SortOrder.Ascending));
                Assert.That(Values(activities, "Date"), Is.EqualTo(new object[] { new DateTime(2026, 1, 5), new DateTime(2026, 3, 2) }));

                ClickHeader(activities, "Person");
                Assert.That(Values(activities, "Person"), Is.EqualTo(new object[] { "Julia", "Tim" }));
                ClickHeader(activities, "Person");
                Assert.That(Values(activities, "Person"), Is.EqualTo(new object[] { "Tim", "Julia" }));

                var unattached = All(form).OfType<DataGridView>().Single(grid => grid.Name == "UnattachedClaims");
                Assert.That(unattached.Columns["ServiceDate"]!.HeaderCell.SortGlyphDirection, Is.EqualTo(SortOrder.Ascending));
                Assert.That(Values(unattached, "ServiceDate"), Is.EqualTo(new object[] { new DateTime(2026, 9, 16), new DateTime(2026, 11, 30) }));
                ClickHeader(unattached, "Provider");
                Assert.That(Values(unattached, "Provider"), Is.EqualTo(new object[] { "NLUC", "Start Hearing" }));
            }
            finally
            {
                form.Close();
            }
        }

        private static object?[] Values(DataGridView grid, string column)
        {
            return grid.Rows.Cast<DataGridViewRow>()
                .Select(row => row.Cells[column].Value)
                .ToArray();
        }

        private static void ClickHeader(DataGridView grid, string columnName)
        {
            var column = grid.Columns[columnName]!;
            var args = new DataGridViewCellMouseEventArgs(
                column.Index,
                -1,
                0,
                0,
                new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
            typeof(DataGridView)
                .GetMethod("OnColumnHeaderMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(grid, [args]);
        }

        private static IEnumerable<Control> All(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (var nested in All(child))
                    yield return nested;
            }
        }
    }
}
