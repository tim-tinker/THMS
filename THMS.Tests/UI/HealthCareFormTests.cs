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

            var tabs = All(form).OfType<TabControl>().Single(control => control.Name == "HealthCareTabs");
            Assert.That(tabs.TabPages.Cast<TabPage>().Select(page => page.Text), Is.EqualTo(new[]
            {
                "Activities",
                "Unattached Claims",
                "Reimbursements",
                "Accounts"
            }));
            var reimbursementTabs = All(form).OfType<TabControl>().Single(control => control.Name == "ReimbursementTabs");
            Assert.That(reimbursementTabs.TabPages.Cast<TabPage>().Select(page => page.Text), Is.EqualTo(new[]
            {
                "Queue",
                "History",
                "Records"
            }));
            var text = string.Join("\n", All(form).Select(control => control.Text));
            Assert.That(text, Does.Contain("Uncovered expenses"));
            Assert.That(text, Does.Contain("Find payment"));
            Assert.That(text, Does.Not.Contain("Link to activity"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Activities"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Unattached Claims"));
            Assert.That(All(form).OfType<Label>().Select(label => label.Text), Does.Not.Contain("Reimbursements"));
            var activityGrid = All(form).OfType<DataGridView>().Single(grid => grid.Name == "Activities");
            Assert.That(activityGrid.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
            {
                "Date", "Person", "Type", "Description", "Claims", "Cost", "Paid", "Uncovered", "Status"
            }));
            Assert.That(All(form).OfType<DataGridView>().Select(grid => grid.Name), Is.EquivalentTo(new[]
            {
                "AnnualSummary",
                "Activities",
                "ActivityClaims",
                "ActivityPayments",
                "UncoveredExpenses",
                "UnattachedClaims",
                "ReimbursementQueue",
                "ReimbursementRequests",
                "HistoryYears",
                "HistoryActivities",
                "HistoryRequests",
                "ReimbursementRecords",
                "ReimbursementActivities",
                "InsuranceSites",
                "SavingsSites",
                "ProviderSites"
            }));
            foreach (var name in new[] { "InsuranceSites", "SavingsSites", "ProviderSites" })
            {
                var sites = All(form).OfType<DataGridView>().Single(grid => grid.Name == name);
                Assert.That(sites.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
                {
                    "Name", "Website"
                }));
            }
            Assert.That(All(form).OfType<SplitContainer>().Select(split => split.Name), Is.EquivalentTo(new[]
            {
                "YearSplit",
                "BandSplit",
                "ClaimSplit",
                "PaymentSplit",
                "QueueSplit",
                "HistoryYearSplit",
                "HistorySplit",
                "RecordSplit",
                "AccountsSplit",
                "SiteSplit"
            }));
            Assert.That(All(form).OfType<SplitContainer>().Where(split => split.Orientation == Orientation.Horizontal).Select(split => split.Name),
                Is.EqualTo(new[] { "YearSplit", "BandSplit", "QueueSplit", "HistoryYearSplit", "HistorySplit", "RecordSplit", "AccountsSplit" }));
            var historyYears = All(form).OfType<DataGridView>().Single(grid => grid.Name == "HistoryYears");
            Assert.That(historyYears.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
            {
                "Year", "Activities", "Billed", "Plan paid", "Patient responsibility", "Paid", "Uncovered"
            }));
            var history = All(form).OfType<DataGridView>().Single(grid => grid.Name == "HistoryActivities");
            Assert.That(history.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
            {
                "Date", "Person", "Description", "Amount", "Status"
            }));

            form.ClientSize = new Size(1280, 800);
            form.Show();
            try
            {
                void AssertNotesFit(Control page)
                {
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

                foreach (TabPage page in tabs.TabPages)
                {
                    tabs.SelectedTab = page;
                    var nested = All(page).OfType<TabControl>().ToList();
                    if (nested.Count == 0)
                    {
                        form.PerformLayout();
                        AssertNotesFit(page);
                    }
                    else
                    {
                        foreach (var childTabs in nested)
                        {
                            foreach (TabPage child in childTabs.TabPages)
                            {
                                childTabs.SelectedTab = child;
                                form.PerformLayout();
                                AssertNotesFit(child);
                            }
                        }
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

                var activities = All(form).OfType<DataGridView>().Single(grid => grid.Name == "Activities");
                var activityFont = activities.ColumnHeadersDefaultCellStyle.Font ?? activities.Font;
                var amountWidth = TextRenderer.MeasureText(
                    (-99999.99m).ToString("C2"),
                    activityFont,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                foreach (var name in new[] { nameof(CareActivityRow.Cost), nameof(CareActivityRow.Paid) })
                {
                    var column = activities.Columns[name]!;
                    Assert.That(column.MinimumWidth, Is.GreaterThanOrEqualTo(amountWidth), name);
                    Assert.That(column.Width, Is.GreaterThanOrEqualTo(amountWidth), name);
                    Assert.That(column.FillWeight, Is.GreaterThan(activities.Columns[nameof(CareActivityRow.Claims)]!.FillWeight), name);
                }

                foreach (var title in new[] { "Annual summary", "Claims", "Payments", "Uncovered expenses" })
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
        public void Request_KeepsTheReimbursementThatWasJustRequested()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            Ready(store, care, "Older", new DateTime(2026, 1, 5));
            var newer = Ready(store, care, "Newer", new DateTime(2026, 6, 1));

            using var form = new HealthCareForm(
                care,
                new TransactionOrchestrator(),
                new AccountOrchestrator(),
                new HouseholdPersonOrchestrator());
            form.Show();
            try
            {
                var tabs = All(form).OfType<TabControl>().Single(control => control.Name == "HealthCareTabs");
                tabs.SelectedIndex = 2;
                var queue = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ReimbursementQueue");
                Assert.That(queue.SelectionMode, Is.EqualTo(DataGridViewSelectionMode.FullRowSelect));
                Assert.That(queue.MultiSelect, Is.True);
                Assert.That(Values(queue, "Description"), Is.EqualTo(new object[] { "Older", "Newer" }));
                queue.ClearSelection();
                queue.Rows[0].Selected = true;
                queue.Rows[1].Selected = true;
                Assert.That(All(form).OfType<Button>().Single(button => button.Name == "RequestReimbursement").Enabled, Is.True);
                Assert.That(HealthCareForm.RequestTotal(new[]
                {
                    (CareQueueActivity)queue.Rows[0].DataBoundItem!,
                    (CareQueueActivity)queue.Rows[1].DataBoundItem!
                }), Is.EqualTo(200m));

                form.RequestAmount(newer.Id, newer.OccurredOn, Guid.NewGuid(), 100m, new DateTime(2026, 1, 9));

                var current = (CareQueueActivity)queue.CurrentRow!.DataBoundItem!;
                Assert.That(current.Description, Is.EqualTo("Newer"));
                Assert.That(current.Status, Is.EqualTo($"Requested {100m:C2}"));
                var rows = queue.Rows.Cast<DataGridViewRow>().Select(row => (CareQueueActivity)row.DataBoundItem!).ToList();
                Assert.That(rows.Single(row => row.Description == "Older").Status, Is.EqualTo("Ready to reimburse"));
                var requests = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ReimbursementRequests");
                var request = (CareQueueRow)requests.CurrentRow!.DataBoundItem!;
                Assert.That(request.Amount, Is.EqualTo(100m));
                Assert.That(request.RequestedOn, Is.EqualTo(new DateTime(2026, 1, 9)));
                Assert.That(request.DepositOn, Is.Null);
            }
            finally
            {
                form.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ClaimColumnMap_SuggestsTheDentalMoneyColumns()
        {
            var headers = new[]
            {
                "Service Date", "Patient", "Provider", "Status", "Billed", "Not Allowed", "Covered Amount",
                "Contracted Amount", "Remaining Balance", "Plan Paid", "Not Covered By Plan",
                "Applied To Deductible", "Patient Responsibility", "My Payments"
            };
            var sheet = new CareClaimSheet
            {
                Headers = headers,
                Rows =
                [
                    new CareClaimSheetRow
                    {
                        SourceRow = 2,
                        Cells = ["08/24/2026", "Timothy", "Ramzey Helal", "Processed", "$2,237.00", "$130.00", "$570.00", "$893.00", "$590.20", "$302.80", "$193.00", "$100.00", "$460.20", "$0.00"]
                    }
                ]
            };
            using var dialog = new CareClaimColumnMapDialog(sheet, CareClaimColumnMapping.Suggest(headers));
            dialog.Show();
            try
            {
                Assert.That(dialog.Controls.Find("PlanPaid", true).OfType<ComboBox>().Single().SelectedItem, Is.EqualTo("Plan Paid"));
                Assert.That(dialog.Controls.Find("PatientResponsibility", true).OfType<ComboBox>().Single().SelectedItem, Is.EqualTo("Patient Responsibility"));
                var label = All(dialog).OfType<Label>().Single(item => item.Text == "Patient responsibility");
                var stack = dialog.Controls.OfType<TableLayoutPanel>().Single();
                Assert.That(stack.ColumnStyles[0].Width, Is.GreaterThanOrEqualTo(label.PreferredSize.Width + label.Margin.Horizontal));
                var instructions = dialog.Controls.Find("ImportInstructions", true).OfType<Label>().Single();
                foreach (var (caption, comboName) in new[]
                {
                    ("Service date", "ServiceDate"),
                    ("Patient", "Patient"),
                    ("Provider", "Provider"),
                    ("Status", "Status"),
                    ("Billed", "Billed"),
                    ("Plan paid", "PlanPaid"),
                    ("Patient responsibility", "PatientResponsibility")
                })
                {
                    var field = All(stack).OfType<Label>().Single(item => item.Text == caption);
                    var combo = dialog.Controls.Find(comboName, true).Single();
                    Assert.That(stack.GetColumn(field), Is.EqualTo(0), caption);
                    Assert.That(stack.GetColumn(combo), Is.EqualTo(1), caption);
                    Assert.That(stack.GetRow(field), Is.EqualTo(stack.GetRow(combo)), caption);
                    Assert.That(stack.GetRow(field), Is.GreaterThan(stack.GetRow(instructions)), caption);
                    Assert.That(field.Right, Is.LessThanOrEqualTo(combo.Left + 1), caption);
                }

                All(dialog).OfType<Button>().Single(button => button.Name == "Continue").PerformClick();
                Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));
                Assert.That(dialog.Map.BilledColumn, Is.EqualTo("Billed"));
                Assert.That(dialog.Map.PlanPaidColumn, Is.EqualTo("Plan Paid"));
                Assert.That(dialog.Map.PatientResponsibilityColumn, Is.EqualTo("Patient Responsibility"));
            }
            finally
            {
                dialog.Close();
            }

            var remembered = CareClaimColumnMapping.Suggest(headers);
            remembered.PlanPaidColumn = "Covered Amount";
            using var again = new CareClaimColumnMapDialog(sheet, remembered);
            Assert.That(again.Controls.Find("PlanPaid", true).OfType<ComboBox>().Single().SelectedItem, Is.EqualTo("Covered Amount"));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void RequestDialog_NamesTheTargetAccountAndTheRequestDate()
        {
            var hsa = new BankAccount { Name = "HSA", Institution = "Fidelity", AccountNumber = "1" };
            using var dialog = new CareRequestDialog([hsa], 300.04m);
            dialog.Show();
            try
            {
                var labels = All(dialog).OfType<Label>().Select(label => label.Text).ToList();
                Assert.That(labels, Does.Contain("Target Account"));
                Assert.That(labels, Does.Not.Contain("Account"));
                var target = All(dialog).OfType<Label>().Single(label => label.Text == "Target Account");
                var stack = dialog.Controls.OfType<TableLayoutPanel>().Single();
                Assert.That(stack.ColumnStyles[0].Width, Is.GreaterThanOrEqualTo(target.PreferredSize.Width + target.Margin.Horizontal));
                var date = dialog.Controls.Find("RequestedOn", true).OfType<DateTimePicker>().Single();
                Assert.That(date.Value.Date, Is.EqualTo(DateTime.Today));
                Assert.That(labels, Does.Contain("Source"));
                var source = dialog.Controls.Find("Source", true).OfType<ComboBox>().Single();
                Assert.That(source.Items, Is.Empty);
                using var form = new HealthCareForm();
                var requests = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ReimbursementRequests");
                Assert.That(requests.Columns["RequestedOn"]!.HeaderText, Is.EqualTo("Requested"));
                Assert.That(requests.Columns["DepositOn"]!.HeaderText, Is.EqualTo("Deposit"));
                var records = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ReimbursementRecords");
                Assert.That(records.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
                {
                    "Date", "Received", "Assigned", "Unaccounted", "Account"
                }));
                var lines = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ReimbursementActivities");
                Assert.That(lines.Columns.Cast<DataGridViewColumn>().Select(column => column.HeaderText), Is.EqualTo(new[]
                {
                    "Date", "Assigned", "Total", "Person", "Description"
                }));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void RequestDialog_LinksTheSelectedSavingsAccount()
        {
            var checking = new BankAccount { Name = "WF Checking", Institution = "Wells Fargo", AccountNumber = "1" };
            var julia = new CareSite { Kind = CareSiteKind.Savings, Name = "Julia HSA", Url = "https://julia.example" };
            var tim = new CareSite
            {
                Kind = CareSiteKind.Savings,
                Name = "Tim HSA",
                Url = "https://www.fidelity.com/" + string.Join("/", Enumerable.Repeat("reimbursement-request", 12))
            };
            var subject = new CareRequestSubject(new DateTime(2026, 8, 24), "Julia", "Crown");
            using var dialog = new CareRequestDialog([checking], 40m, [tim, julia], subject);
            dialog.Show();
            try
            {
                Assert.That(dialog.FormBorderStyle, Is.EqualTo(FormBorderStyle.Sizable));
                Assert.That(dialog.ClientSize.Width, Is.GreaterThanOrEqualTo(760));
                Assert.That(dialog.Controls.Find("ActivityDate", true).OfType<Label>().Single().Text, Is.EqualTo(subject.Date.ToString("d")));
                Assert.That(dialog.Controls.Find("ActivityPerson", true).OfType<Label>().Single().Text, Is.EqualTo("Julia"));
                Assert.That(dialog.Controls.Find("ActivityDescription", true).OfType<Label>().Single().Text, Is.EqualTo("Crown"));
                Assert.That(dialog.Controls.Find("ActivityDate", true).OfType<TextBox>(), Is.Empty);
                var source = dialog.Controls.Find("Source", true).OfType<ComboBox>().Single();
                Assert.That(source.Items.Cast<string>(), Is.EqualTo(new[] { "Julia HSA", "Tim HSA" }));
                var link = dialog.Controls.Find("SourceLink", true).OfType<LinkLabel>().Single();
                Assert.That(link.Text.Replace("\u200b", ""), Is.EqualTo("https://julia.example"));
                var line = TextRenderer.MeasureText("Ag", link.Font).Height;
                Assert.That(link.Height, Is.GreaterThanOrEqualTo(line * 2));
                Assert.That(link.Width, Is.GreaterThan(200));
                source.SelectedIndex = 1;
                Assert.That(link.Text.Replace("\u200b", ""), Does.StartWith("https://www.fidelity.com/"));
                Assert.That(link.Height, Is.GreaterThan(line * 2));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void RequestDialog_KeepsAnAmountThatCoversAnotherActivity()
        {
            var checking = new BankAccount { Name = "WF Checking", Institution = "Wells Fargo", AccountNumber = "1" };
            var crown = new CareRequestCandidate
            {
                ActivityId = Guid.NewGuid(),
                Date = new DateTime(2026, 8, 24),
                Person = "Tim",
                Description = "Crown",
                Ready = 100m
            };
            var visit = new CareRequestCandidate
            {
                ActivityId = Guid.NewGuid(),
                Date = new DateTime(2026, 9, 2),
                Person = "Julia",
                Description = "Visit",
                Ready = 80m
            };
            using var dialog = new CareRequestDialog(
                [checking],
                crown.Ready,
                sources: null,
                subject: new CareRequestSubject(crown.Date, crown.Person, crown.Description),
                candidates: [crown, visit]);
            dialog.Show();
            try
            {
                var amount = dialog.Controls.Find("Amount", true).OfType<NumericUpDown>().Single();
                Assert.That(amount.Maximum, Is.EqualTo(180m));
                Assert.That(amount.Value, Is.EqualTo(100m));
                amount.Value = 150m;
                Assert.That(amount.Value, Is.EqualTo(150m));
                Assert.That(dialog.Covered(), Is.EqualTo(new[] { (crown.ActivityId, 100m), (visit.ActivityId, 50m) }));
                var grid = dialog.Controls.Find("CoveredActivities", true).OfType<DataGridView>().Single();
                Assert.That(grid.Rows.Cast<DataGridViewRow>().Select(row => ((CoverageAmount(row), row.Cells[2].Value))),
                    Is.EqualTo(new[] { (100m, (object)"Crown"), (50m, (object)"Visit") }));
            }
            finally
            {
                dialog.Close();
            }
        }

        private static decimal CoverageAmount(DataGridViewRow row) =>
            row.Cells[3].Value is decimal amount ? amount : 0m;

        [Test]
        [Apartment(ApartmentState.STA)]
        public void SiteDialog_OpensWideEnoughForAWebsiteAndCanGrow()
        {
            using var dialog = new CareSiteDialog("Cigna", "https://my.cigna.com/web/public/guest", "Insurance");
            dialog.Show();
            try
            {
                Assert.That(dialog.FormBorderStyle, Is.EqualTo(FormBorderStyle.Sizable));
                Assert.That(dialog.ClientSize.Width, Is.GreaterThanOrEqualTo(760));
                var website = dialog.Controls.Find("Website", true).OfType<TextBox>().Single();
                var before = website.Width;
                dialog.ClientSize = new Size(dialog.ClientSize.Width + 200, dialog.ClientSize.Height);
                Assert.That(website.Width, Is.GreaterThan(before));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ClaimDialog_StartsFromTheActivity()
        {
            using var dialog = new CareClaimDialog(new DateTime(2026, 8, 24), "Julia");
            dialog.Show();
            try
            {
                Assert.That(dialog.Controls.Find("ServiceDate", true).OfType<DateTimePicker>().Single().Value.Date, Is.EqualTo(new DateTime(2026, 8, 24)));
                Assert.That(dialog.Controls.Find("Patient", true).OfType<TextBox>().Single().Text, Is.EqualTo("Julia"));
                Assert.That(dialog.Controls.Find("Status", true).OfType<TextBox>().Single().Text, Is.EqualTo("Processed"));
                Assert.That(dialog.Billed, Is.EqualTo(0m));
                Assert.That(dialog.PlanPaid, Is.EqualTo(0m));
                Assert.That(dialog.PatientResponsibility, Is.EqualTo(0m));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        public void Request_EnablesForAReadySelectionAndStartsAtTheSumOfTheAmounts()
        {
            var crown = new CareQueueActivity { Amount = 273.54m, Ready = 273.54m };
            var visit = new CareQueueActivity { Amount = 180m, Ready = 180m };
            var partial = new CareQueueActivity { Amount = 180m, Ready = 80m };
            var waiting = new CareQueueActivity { Amount = 40m, Ready = 0m };

            Assert.That(HealthCareForm.CanRequest([crown]), Is.True);
            Assert.That(HealthCareForm.CanRequest([crown, visit]), Is.True);
            Assert.That(HealthCareForm.RequestTotal([crown, visit]), Is.EqualTo(453.54m));
            Assert.That(HealthCareForm.CanRequest([crown, partial]), Is.False);
            Assert.That(HealthCareForm.CanRequest([crown, waiting]), Is.False);
            Assert.That(HealthCareForm.CanRequest([]), Is.False);
            Assert.That(HealthCareForm.RequestTotal([partial]), Is.EqualTo(80m));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void RequestDialog_DefaultsToTheSumOfTheSelectedActivities()
        {
            var checking = new BankAccount { Name = "WF Checking", Institution = "Wells Fargo", AccountNumber = "1" };
            var crown = new CareRequestCandidate
            {
                ActivityId = Guid.NewGuid(),
                Date = new DateTime(2026, 8, 24),
                Person = "Tim",
                Description = "Crown",
                Ready = 273.54m
            };
            var visit = new CareRequestCandidate
            {
                ActivityId = Guid.NewGuid(),
                Date = new DateTime(2026, 9, 2),
                Person = "Julia",
                Description = "Visit",
                Ready = 180m
            };
            using var dialog = new CareRequestDialog([checking], 453.54m, candidates: [crown, visit]);
            dialog.Show();
            try
            {
                var amount = dialog.Controls.Find("Amount", true).OfType<NumericUpDown>().Single();
                Assert.That(amount.Value, Is.EqualTo(453.54m));
                Assert.That(dialog.Covered(), Is.EqualTo(new[]
                {
                    (crown.ActivityId, 273.54m),
                    (visit.ActivityId, 180m)
                }));
                Assert.That(dialog.Controls.Find("CoverageNote", true).OfType<Label>().Single().Text, Does.Contain("sum of the selected activities"));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        public void AccountToShow_UsesTheTargetUntilTheDepositAccountIsKnown()
        {
            Assert.That(HealthCareForm.AccountToShow("HSA", null), Is.EqualTo("HSA"));
            Assert.That(HealthCareForm.AccountToShow("HSA", ""), Is.EqualTo("HSA"));
            Assert.That(HealthCareForm.AccountToShow("HSA", "WF Checking"), Is.EqualTo("WF Checking"));
        }

        [Test]
        public void ReimbursementWindow_StartsOnTheRequestAndStopsTwoWeeksLater()
        {
            var requested = new DateTime(2026, 1, 9);
            var (from, through) = HealthCareForm.ReimbursementWindow(requested);
            Assert.That(from, Is.EqualTo(requested));
            var twoWeeks = requested.AddDays(14);
            Assert.That(through, Is.EqualTo(twoWeeks < DateTime.Today ? twoWeeks : DateTime.Today));

            var recent = DateTime.Today.AddDays(-3);
            var (recentFrom, recentThrough) = HealthCareForm.ReimbursementWindow(recent);
            Assert.That(recentFrom, Is.EqualTo(recent.Date));
            Assert.That(recentThrough, Is.EqualTo(DateTime.Today));
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ReconcileReimbursement_StartsOnTheTargetAccount()
        {
            var hsa = new BankAccount { Name = "HSA", Institution = "Fidelity", AccountNumber = "1" };
            var checking = new BankAccount { Name = "WF Checking", Institution = "Wells Fargo", AccountNumber = "2" };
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
                        Account = "WF Checking",
                        Description = "HSA deposit",
                        Amount = 300.04m
                    }
                ];
            };
            var fromDate = new DateTime(2026, 1, 20);
            var throughDate = new DateTime(2026, 12, 13);
            using var dialog = new CareTransactionDialog(
                search,
                fromDate,
                throughDate,
                [checking, hsa],
                canLink: true,
                selectedAccountId: checking.Id,
                captureAmount: false,
                title: "Reconcile Reimbursement");

            Assert.That(dialog.Text, Is.EqualTo("Reconcile Reimbursement"));
            Assert.That(calls, Is.EqualTo(new[] { (fromDate, throughDate, (Guid?)checking.Id) }));
            Assert.That(dialog.Controls.Find("Amount", true), Is.Empty);
            var account = dialog.Controls.Find("Account", true).OfType<ComboBox>().Single();
            Assert.That(account.Items[0], Is.EqualTo("Any account"));
            Assert.That(account.SelectedItem, Is.EqualTo("WF Checking"));
            var save = dialog.Controls.Find("Save", true).OfType<Button>().Single();
            Assert.That(save.Text, Is.EqualTo("Reconcile"));

            dialog.Show();
            try
            {
                account.SelectedIndex = 0;
                dialog.Controls.Find("Find", true).OfType<Button>().Single().PerformClick();
                Assert.That(calls[1].AccountId, Is.Null);

                account.SelectedItem = "HSA";
                dialog.Controls.Find("Find", true).OfType<Button>().Single().PerformClick();
                Assert.That(calls[2], Is.EqualTo((fromDate, throughDate, (Guid?)hsa.Id)));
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
        public void FindPayment_LimitsTheAmountAndChecksActivitiesInTheRange()
        {
            var fromDate = new DateTime(2026, 6, 1);
            var throughDate = new DateTime(2026, 6, 30);
            CareTransactionSearch search = (_, _, _) =>
            [
                new CareTransactionChoice
                {
                    TransactionId = Guid.NewGuid(),
                    Date = fromDate,
                    Account = "AMEX",
                    Description = "Dental",
                    Amount = -586m,
                    AlreadyApplied = -460.20m
                }
            ];
            var audited = new List<(DateTime From, DateTime Through)>();
            CareActivityAudit audit = (from, through) =>
            {
                audited.Add((from, through));
                return
                [
                    new CarePaymentAuditRow
                    {
                        Activities = "Tim Crown",
                        Date = fromDate,
                        Account = "AMEX",
                        Description = "Dental",
                        Charge = -586m,
                        Applied = -700m
                    }
                ];
            };
            using var dialog = new CareTransactionDialog(search, fromDate, throughDate, [], canLink: true, audit);
            dialog.Show();
            try
            {
                Assert.That(audited, Does.Contain((fromDate, throughDate)));
                var amount = dialog.Controls.Find("Amount", true).OfType<NumericUpDown>().Single();
                Assert.That(amount.Minimum, Is.EqualTo(-125.80m));
                Assert.That(amount.Value, Is.EqualTo(-125.80m));
                Assert.That(dialog.Controls.Find("LeftToApply", true).OfType<Label>().Single().Text, Does.Contain((-125.80m).ToString("c2")));
                Assert.That(dialog.Controls.Find("ActivityCheck", true).OfType<Label>().Single().Text, Does.Contain("more than the charge"));
                var problems = dialog.Controls.Find("OverApplied", true).OfType<DataGridView>().Single();
                Assert.That(problems.Visible, Is.True);
                Assert.That(problems.Rows[0].Cells["Activities"].Value, Is.EqualTo("Tim Crown"));
                Assert.That(problems.Rows[0].Cells["Applied"].Value, Is.EqualTo(-700m));
                Assert.That(dialog.Controls.Find("Save", true).OfType<Button>().Single().Enabled, Is.True);
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void EditPayment_ChangesOnlyTheAmountApplied()
        {
            using var dialog = new CarePaymentAmountDialog(
                new DateTime(2026, 6, 1),
                "AMEX",
                "Crown",
                -586m,
                -586m);
            dialog.Show();
            try
            {
                var amount = dialog.Controls.Find("Amount", true).OfType<NumericUpDown>().Single();
                Assert.That(amount.Value, Is.EqualTo(-586m));
                Assert.That(dialog.Controls.Find("Transaction", true).OfType<Label>().Single().Text, Is.EqualTo((-586m).ToString("c2")));
                var label = All(dialog).OfType<Label>().Single(item => item.Text == "Amount to apply");
                var textWidth = TextRenderer.MeasureText(
                    "Amount to apply",
                    label.Font,
                    Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                Assert.That(label.ClientSize.Width, Is.GreaterThanOrEqualTo(textWidth));

                amount.Value = -460.20m;
                All(dialog).OfType<Button>().Single(button => button.Name == "Save").PerformClick();
                Assert.That(dialog.DialogResult, Is.EqualTo(DialogResult.OK));
                Assert.That(dialog.Amount, Is.EqualTo(-460.20m));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void EditPayment_LimitsTheAmountToWhatOtherActivitiesLeft()
        {
            using var dialog = new CarePaymentAmountDialog(
                new DateTime(2026, 6, 1),
                "AMEX",
                "Crown",
                -586m,
                -500m,
                appliedByOthers: -125.80m);
            dialog.Show();
            try
            {
                var amount = dialog.Controls.Find("Amount", true).OfType<NumericUpDown>().Single();
                Assert.That(amount.Minimum, Is.EqualTo(-460.20m));
                Assert.That(amount.Maximum, Is.EqualTo(-0.01m));
                Assert.That(amount.Value, Is.EqualTo(-460.20m));
                Assert.That(dialog.Controls.Find("LeftToApply", true).OfType<Label>().Single().Text, Does.Contain("limited"));
                Assert.Throws<ArgumentOutOfRangeException>(() => amount.Value = -500m);
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void EditPayment_IsAvailableForTheSelectedPayment()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            var activity = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2026, 6, 1),
                Kind = CareActivityKind.Dental,
                Description = "Crown"
            };
            care.SaveActivity(activity);
            care.LinkPayment(activity.Id, Guid.NewGuid(), -586m, -586m);

            using var form = new HealthCareForm(
                care,
                new TransactionOrchestrator(),
                new AccountOrchestrator(),
                new HouseholdPersonOrchestrator());
            form.Show();
            try
            {
                var payments = All(form).OfType<DataGridView>().Single(grid => grid.Name == "ActivityPayments");
                Assert.That(payments.Rows.Count, Is.EqualTo(1));
                Assert.That(payments.Rows[0].Cells["Amount"].Value, Is.EqualTo(-586m));
                if (payments.CurrentCell is null)
                    payments.CurrentCell = payments.Rows[0].Cells[0];
                Assert.That(All(form).OfType<Button>().Single(button => button.Name == "EditPayment").Enabled, Is.True);
            }
            finally
            {
                form.Close();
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

                var box = All(dialog).OfType<ThmsTextBox>().Single(item => item.Name == "Description");
                var width = box.Width;
                var height = box.Height;
                dialog.ClientSize = new Size(dialog.ClientSize.Width + 180, dialog.ClientSize.Height + 80);
                dialog.PerformLayout();
                Assert.That(box.Width, Is.GreaterThan(width));
                Assert.That(box.Height, Is.GreaterThan(height));
                Assert.That(box.AllowDrop, Is.True);
                Assert.That(box.AcceptsReturn, Is.True);
                box.Text = "Visit";
                box.SelectionStart = box.Text.Length;
                box.InsertText(" for a crown\r\n");
                Assert.That(box.Text, Is.EqualTo("Visit for a crown"));
                box.Paste(new string('x', 250));
                Assert.That(box.Text, Does.Contain("Visit for a crown"));
                Assert.That(box.Text.Length, Is.GreaterThan(200));

                using var line = new ThmsTextBox();
                line.InsertText("One\r\nTwo");
                Assert.That(line.AllowDrop, Is.True);
                Assert.That(line.Text, Is.EqualTo("One Two"));

                using var notes = new ThmsTextBox { ReadOnly = true, Text = "Keep" };
                notes.InsertText("Nope");
                Assert.That(notes.Text, Is.EqualTo("Keep"));
            }
            finally
            {
                dialog.Close();
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void AnnualSummary_ListsActivitiesForTheSelectedYear()
        {
            var store = new InMemoryHealthCareStore();
            var care = new HealthCareOrchestrator(store);
            care.SaveActivity(new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = new DateTime(2025, 3, 2),
                Kind = CareActivityKind.Medical,
                Description = "Older"
            });
            care.SaveActivity(new CareActivity
            {
                PersonName = "Julia",
                OccurredOn = new DateTime(2026, 1, 5),
                Kind = CareActivityKind.Dental,
                Description = "Newer"
            });

            using var form = new HealthCareForm(
                care,
                new TransactionOrchestrator(),
                new AccountOrchestrator(),
                new HouseholdPersonOrchestrator());
            form.Show();
            try
            {
                var years = All(form).OfType<DataGridView>().Single(grid => grid.Name == "AnnualSummary");
                var activities = All(form).OfType<DataGridView>().Single(grid => grid.Name == "Activities");
                Assert.That(Values(years, "Year"), Is.EqualTo(new object[] { 2025, 2026 }));
                Assert.That(years.CurrentRow!.Cells["Year"].Value, Is.EqualTo(2026));
                Assert.That(Values(activities, "Description"), Is.EqualTo(new object[] { "Newer" }));

                var older = years.Rows.Cast<DataGridViewRow>().Single(row => (int)row.Cells["Year"].Value! == 2025);
                years.CurrentCell = older.Cells[0];
                Assert.That(years.CurrentRow!.Cells["Year"].Value, Is.EqualTo(2025));
                Assert.That(Values(activities, "Description"), Is.EqualTo(new object[] { "Older" }));
            }
            finally
            {
                form.Close();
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

        private static CareActivity Ready(InMemoryHealthCareStore store, HealthCareOrchestrator care, string description, DateTime date)
        {
            var activity = new CareActivity
            {
                PersonName = "Tim",
                OccurredOn = date,
                Kind = CareActivityKind.Medical,
                Description = description
            };
            care.SaveActivity(activity);
            store.SaveClaim(new CareClaim
            {
                ActivityId = activity.Id,
                ServiceDate = date,
                Patient = "Tim",
                Provider = "Clinic",
                Status = "Processed",
                Billed = -100m,
                PatientResponsibility = -100m
            });
            care.LinkPayment(activity.Id, Guid.NewGuid(), -100m, -100m);
            return activity;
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
