using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Household;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Orchestrators;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class WithholdingDialog : Form
    {
        private readonly IncomeOrchestrator _income;
        private readonly HouseholdPersonOrchestrator _people;
        private readonly WithholdingOrchestrator _withholding;
        private readonly Func<DateTime> _today;
        private readonly Font _boldFont;
        private readonly ToolTip _tips = new() { ShowAlways = true };
        private readonly NumericUpDown _taxYear;
        private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList, Name = "FilingStatus" };
        private readonly NumericUpDown _other = MoneyInput("OtherIncome");
        private readonly NumericUpDown _adjustments = MoneyInput("Adjustments");
        private readonly NumericUpDown _itemized = MoneyInput("ItemizedDeductions");
        private readonly NumericUpDown _credits = MoneyInput("Credits");
        private readonly NumericUpDown _additional = MoneyInput("AdditionalStandardDeduction");
        private readonly ComboBox _defaultFrequency = new() { DropDownStyle = ComboBoxStyle.DropDownList, Name = "PayFrequency" };
        private readonly NumericUpDown _projected = ReadOnlyMoney("ProjectedWages");
        private readonly NumericUpDown _deduction = ReadOnlyMoney("DeductionUsed");
        private readonly NumericUpDown _taxable = ReadOnlyMoney("TaxableIncome");
        private readonly NumericUpDown _incomeTax = ReadOnlyMoney("IncomeTax");
        private readonly NumericUpDown _afterCredits = ReadOnlyMoney("TaxAfterCredits");
        private readonly NumericUpDown _withheld = ReadOnlyMoney("YearToDateWithheld");
        private readonly NumericUpDown _ifUnchanged = ReadOnlyMoney("WithholdingIfUnchanged");
        private readonly NumericUpDown _balanceUnchanged = ReadOnlySigned("BalanceIfUnchanged");
        private readonly NumericUpDown _balanceRest = ReadOnlySigned("BalanceIfRestOfYear");
        private readonly NumericUpDown _balanceFull = ReadOnlySigned("BalanceIfFullYear");
        private readonly ThmsTextBox _explanation = new()
        {
            Name = "Explanation",
            ReadOnly = true,
            Multiline = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            TabStop = false,
            Height = 96
        };
        private readonly DataGridView _jobs = Grid("Jobs");
        private readonly DataGridView _forms = Grid("Forms");
        private readonly ThmsButton _saveRest = new() { Text = "Save W-4s to file now", Name = "SaveRestOfYear" };
        private readonly ThmsButton _saveFull = new() { Text = "Save January W-4s", Name = "SaveFullYear" };
        private readonly Label _saveStatus = new() { Name = "SaveStatus", AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        private readonly Dictionary<string, PayFrequency> _overrides = new(StringComparer.Ordinal);
        private WithholdingPlan? _plan;
        private int _loadedYear;
        private bool _ready;
        private bool _suspend;
        private bool _additionalEdited;

        public WithholdingDialog()
            : this(new IncomeOrchestrator(), new HouseholdPersonOrchestrator(), new WithholdingOrchestrator(), static () => DateTime.Today)
        {
        }

        internal WithholdingDialog(
            IncomeOrchestrator income,
            HouseholdPersonOrchestrator people,
            WithholdingOrchestrator withholding,
            Func<DateTime> today)
        {
            ArgumentNullException.ThrowIfNull(today);
            _income = income;
            _people = people;
            _withholding = withholding;
            _today = today;
            Font = new Font("Segoe UI", 9F);
            _boldFont = new Font(Font, FontStyle.Bold);
            var year = today().Year;
            _taxYear = new NumericUpDown
            {
                Name = "TaxYear",
                DecimalPlaces = 0,
                Minimum = 1950,
                Maximum = 2100,
                Increment = 1,
                Value = Math.Clamp(year, 1950, 2100),
                TextAlign = HorizontalAlignment.Right
            };

            Text = "W-4 withholding";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(1100, 860);
            ClientSize = new Size(1240, 920);
            _explanation.BackColor = BackColor;

            _status.Items.AddRange(new object[]
            {
                Choice(FilingStatus.MarriedFilingJointly),
                Choice(FilingStatus.Single),
                Choice(FilingStatus.MarriedFilingSeparately),
                Choice(FilingStatus.HeadOfHousehold)
            });
            _defaultFrequency.Items.AddRange(new object[]
            {
                new PayChoice(PayFrequency.Weekly, "Weekly (52)"),
                new PayChoice(PayFrequency.Biweekly, "Biweekly (26)"),
                new PayChoice(PayFrequency.Semimonthly, "Semimonthly (24)"),
                new PayChoice(PayFrequency.Monthly, "Monthly (12)")
            });
            _defaultFrequency.SelectedIndex = 1;

            _tips.SetToolTip(_other, "Interest, ordinary dividends, and other income that is not on a W-2.");
            _tips.SetToolTip(_adjustments, "Student loan interest and other adjustments to income.");
            _tips.SetToolTip(_itemized, "Leave at zero to use the standard deduction.");
            _tips.SetToolTip(_credits, "Child tax credit and other credits. For 2026 the child tax credit is $2,200 per qualifying child under 17.");
            _tips.SetToolTip(_additional, "Extra standard deduction for age 65 or blindness. Filled in from a saved birth year until you change it.");
            _tips.SetToolTip(_defaultFrequency, "Used when a job has fewer than two pay dates this year. Change a job's frequency in the grid when the dates are wrong.");

            var tabs = new ThmsTabControl { Name = "CalculatorTabs", Dock = DockStyle.Fill, MaxTabWidth = 160 };
            tabs.TabPages.Add(ProjectionPage());
            tabs.TabPages.Add(FormsPage());
            Controls.Add(tabs);

            _taxYear.ValueChanged += OnInputChanged;
            _status.SelectedIndexChanged += OnInputChanged;
            _other.ValueChanged += OnInputChanged;
            _adjustments.ValueChanged += OnInputChanged;
            _itemized.ValueChanged += OnInputChanged;
            _credits.ValueChanged += OnInputChanged;
            _additional.ValueChanged += OnInputChanged;
            _defaultFrequency.SelectedIndexChanged += OnInputChanged;
            _jobs.CellValueChanged += OnJobFrequency;
            _jobs.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (_jobs.IsCurrentCellDirty)
                    _jobs.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _jobs.DataError += (_, args) => args.ThrowException = false;
            _saveRest.Click += (_, _) => SaveRecommendations(restOfYear: true);
            _saveFull.Click += (_, _) => SaveRecommendations(restOfYear: false);

            LoadAssumptions();
            _ready = true;
            Recalculate();
            BindForms();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_ready)
                return;
            Recalculate();
            BindForms();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _boldFont.Dispose();
                _tips.Dispose();
            }

            base.Dispose(disposing);
        }

        private TabPage ProjectionPage()
        {
            var page = new TabPage("Projection") { Name = "Projection" };
            var inputs = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                ColumnCount = 2,
                Padding = new Padding(8, 8, 8, 0)
            };
            inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            inputs.Controls.Add(InputColumn(), 0, 0);
            inputs.Controls.Add(ResultColumn(), 1, 0);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = false,
                Padding = new Padding(12, 4, 12, 8)
            };
            buttons.Controls.Add(_saveRest);
            buttons.Controls.Add(_saveFull);
            buttons.Controls.Add(_saveStatus);

            var header = new Panel { Dock = DockStyle.Top, Height = 400, AutoScroll = true, Name = "ProjectionHeader" };
            header.Controls.Add(inputs);
            _explanation.Dock = DockStyle.Top;
            _explanation.Height = 80;

            ConfigureJobs();
            page.Controls.Add(_jobs);
            page.Controls.Add(buttons);
            page.Controls.Add(_explanation);
            page.Controls.Add(header);
            return page;
        }

        private Control InputColumn()
        {
            var table = Rows();
            Section(table, "Household");
            AddRow(table, "Tax year", _taxYear);
            AddRow(table, "Filing status", _status);
            AddRow(table, "Other income", _other);
            AddRow(table, "Adjustments to income", _adjustments);
            AddRow(table, "Itemized deductions", _itemized);
            AddRow(table, "Tax credits", _credits);
            AddRow(table, "Additional standard deduction", _additional);
            AddRow(table, "Pay frequency if dates are missing", _defaultFrequency);
            return table;
        }

        private Control ResultColumn()
        {
            var table = Rows();
            Section(table, "Tax");
            AddRow(table, "Projected wages", _projected);
            AddRow(table, "Deduction", _deduction);
            AddRow(table, "Taxable income", _taxable);
            AddRow(table, "Income tax", _incomeTax);
            AddRow(table, "Tax after credits", _afterCredits);
            Section(table, "Withholding");
            AddRow(table, "Withheld so far", _withheld);
            AddRow(table, "If the W-4s stay as they are", _ifUnchanged);
            AddRow(table, "Balance if the W-4s stay", _balanceUnchanged);
            AddRow(table, "Balance if you file now", _balanceRest);
            AddRow(table, "Full-year balance of the January W-4s", _balanceFull);
            return table;
        }

        private TabPage FormsPage()
        {
            var page = new TabPage("W-4s") { Name = "W4s" };
            _forms.Columns.Add(TextColumn("EffectiveDate", "Effective", "d"));
            _forms.Columns.Add(TextColumn("Person", "Person", ""));
            _forms.Columns.Add(TextColumn("Employer", "Employer", ""));
            _forms.Columns.Add(TextColumn("Status", "Filing status", ""));
            _forms.Columns.Add(TextColumn("Step2", "Step 2", ""));
            _forms.Columns.Add(MoneyColumn("Credits", "Step 3"));
            _forms.Columns.Add(MoneyColumn("OtherIncome", "4(a)"));
            _forms.Columns.Add(MoneyColumn("Deductions", "4(b)"));
            _forms.Columns.Add(MoneyColumn("ExtraWithholding", "4(c)"));
            _forms.Columns.Add(TextColumn("Notes", "Notes", ""));
            _forms.CellDoubleClick += (_, _) => EditForm();

            var add = new ThmsButton { Text = "Add", Name = "AddW4" };
            var edit = new ThmsButton { Text = "Edit", Name = "EditW4" };
            var delete = new ThmsButton { Text = "Delete", Name = "DeleteW4" };
            add.Click += (_, _) => AddForm();
            edit.Click += (_, _) => EditForm();
            delete.Click += (_, _) => DeleteForm();
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                Padding = new Padding(12, 8, 12, 12)
            };
            buttons.Controls.Add(add);
            buttons.Controls.Add(edit);
            buttons.Controls.Add(delete);
            page.Controls.Add(_forms);
            page.Controls.Add(buttons);
            return page;
        }

        private void ConfigureJobs()
        {
            _jobs.ReadOnly = false;
            _jobs.EditMode = DataGridViewEditMode.EditOnEnter;
            _jobs.Columns.Add(TextColumn("Person", "Person", ""));
            _jobs.Columns.Add(TextColumn("Employer", "Employer", ""));
            _jobs.Columns.Add(new DataGridViewComboBoxColumn
            {
                Name = "Frequency",
                HeaderText = "Pay frequency",
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.ComboBox,
                DataSource = new[]
                {
                    new PayChoice(PayFrequency.Weekly, "Weekly"),
                    new PayChoice(PayFrequency.Biweekly, "Biweekly"),
                    new PayChoice(PayFrequency.Semimonthly, "Semimonthly"),
                    new PayChoice(PayFrequency.Monthly, "Monthly")
                },
                ValueMember = nameof(PayChoice.Frequency),
                DisplayMember = nameof(PayChoice.Label)
            });
            _jobs.Columns.Add(TextColumn("Checks", "Checks left", ""));
            var wages = MoneyColumn("Wages", "Projected wages");
            wages.Name = "Wages";
            _jobs.Columns.Add(wages);
            _jobs.Columns.Add(TextColumn("Withheld", "Withheld", ""));
            _jobs.Columns.Add(TextColumn("OnFile", "On file", ""));
            _jobs.Columns.Add(TextColumn("FileNow", "File now", ""));
            _jobs.Columns.Add(TextColumn("January", "January", ""));
            foreach (DataGridViewColumn column in _jobs.Columns)
                column.ReadOnly = column.Name != "Frequency";
        }

        private void OnInputChanged(object? sender, EventArgs e)
        {
            if (!_ready || _suspend)
                return;
            if (ReferenceEquals(sender, _additional))
                _additionalEdited = true;
            if (ReferenceEquals(sender, _taxYear))
            {
                SaveAssumptions(_loadedYear);
                LoadAssumptions();
            }
            else if (ReferenceEquals(sender, _status) && !_additionalEdited)
            {
                SetAdditionalFromAge();
            }

            Recalculate();
        }

        private void OnJobFrequency(object? sender, DataGridViewCellEventArgs e)
        {
            if (_suspend || e.RowIndex < 0 || e.ColumnIndex < 0)
                return;
            if (_jobs.Columns[e.ColumnIndex].Name != "Frequency")
                return;
            var row = _jobs.Rows[e.RowIndex];
            if (row.Tag is not string key || row.Cells[e.ColumnIndex].Value is not PayFrequency frequency)
                return;
            _overrides[key] = frequency;
            Recalculate();
        }

        private void LoadAssumptions()
        {
            var year = (int)_taxYear.Value;
            _loadedYear = year;
            var saved = _withholding.GetAssumptions(year);
            _suspend = true;
            try
            {
                if (saved is null)
                {
                    _additionalEdited = false;
                    SelectStatus(_people.GetAll().Count >= 2
                        ? FilingStatus.MarriedFilingJointly
                        : FilingStatus.Single);
                    Set(_other, 0m);
                    Set(_adjustments, 0m);
                    Set(_itemized, 0m);
                    Set(_credits, 0m);
                    SetAdditionalFromAge();
                }
                else
                {
                    _additionalEdited = true;
                    SelectStatus(saved.FilingStatus);
                    Set(_other, saved.OtherIncome);
                    Set(_adjustments, saved.Adjustments);
                    Set(_itemized, saved.ItemizedDeductions);
                    Set(_credits, saved.Credits);
                    Set(_additional, saved.AdditionalStandardDeduction);
                }
            }
            finally
            {
                _suspend = false;
            }
        }

        private void SetAdditionalFromAge()
        {
            var year = FederalTaxYear.For((int)_taxYear.Value);
            var amount = year is null
                ? 0m
                : W4WithholdingPlanner.AdditionalStandardDeductionForAge(year, SelectedStatus(), _people.GetAll());
            _suspend = true;
            try
            {
                Set(_additional, amount);
            }
            finally
            {
                _suspend = false;
            }
        }

        private void SaveAssumptions(int year)
        {
            if (year < 1950 || year > 2100)
                return;
            var assumptions = _withholding.GetAssumptions(year) ?? new WithholdingAssumptions { TaxYear = year };
            assumptions.TaxYear = year;
            assumptions.FilingStatus = SelectedStatus();
            assumptions.OtherIncome = _other.Value;
            assumptions.Adjustments = _adjustments.Value;
            assumptions.ItemizedDeductions = _itemized.Value;
            assumptions.Credits = _credits.Value;
            assumptions.AdditionalStandardDeduction = _additional.Value;
            _withholding.Save(assumptions);
        }

        private void Recalculate()
        {
            if (_suspend)
                return;
            SaveAssumptions((int)_taxYear.Value);
            try
            {
                _plan = W4WithholdingPlanner.Calculate(Request());
                ShowPlan(_plan);
            }
            catch (InvalidOperationException ex)
            {
                _plan = null;
                ShowEmpty(ex.Message);
            }
        }

        private W4WithholdingRequest Request() => new()
        {
            TaxYear = (int)_taxYear.Value,
            AsOf = _today(),
            FilingStatus = SelectedStatus(),
            OtherIncome = _other.Value,
            Adjustments = _adjustments.Value,
            ItemizedDeductions = _itemized.Value,
            Credits = _credits.Value,
            AdditionalStandardDeduction = _additional.Value,
            DefaultFrequency = SelectedFrequency(),
            FrequencyOverrides = _overrides,
            Payslips = _income.GetPayslips(),
            Forms = _income.GetFormW2s(),
            People = _people.GetAll(),
            FormsW4 = _withholding.GetForms()
        };

        private void ShowPlan(WithholdingPlan plan)
        {
            _suspend = true;
            try
            {
                Set(_projected, plan.ProjectedWages);
                Set(_deduction, plan.DeductionUsed);
                Set(_taxable, plan.TaxableIncome);
                Set(_incomeTax, plan.IncomeTax);
                Set(_afterCredits, plan.TaxAfterCredits);
                Set(_withheld, plan.YearToDateWithheld);
                Set(_ifUnchanged, plan.WithholdingIfUnchanged);
                Set(_balanceUnchanged, plan.BalanceIfUnchanged);
                Set(_balanceRest, plan.BalanceIfRestOfYear);
                Set(_balanceFull, plan.BalanceIfFullYear);
                _balanceUnchanged.ForeColor = BalanceColor(plan.BalanceIfUnchanged);
                _balanceRest.ForeColor = BalanceColor(plan.BalanceIfRestOfYear);
                _balanceFull.ForeColor = BalanceColor(plan.BalanceIfFullYear);
                _saveRest.Enabled = plan.CanReviseThisYear;
                _saveFull.Enabled = plan.Jobs.Any(job => job.ReviseForFullYear);
                BindJobs(plan);
            }
            finally
            {
                _suspend = false;
            }

            _explanation.Text = plan.Explanation;
        }

        private void ShowEmpty(string message)
        {
            _suspend = true;
            try
            {
                foreach (var input in new[] { _projected, _deduction, _taxable, _incomeTax, _afterCredits, _withheld, _ifUnchanged })
                    Set(input, 0m);
                Set(_balanceUnchanged, 0m);
                Set(_balanceRest, 0m);
                Set(_balanceFull, 0m);
                _jobs.Rows.Clear();
                _saveRest.Enabled = false;
                _saveFull.Enabled = false;
            }
            finally
            {
                _suspend = false;
            }

            _explanation.Text = message;
        }

        private void BindJobs(WithholdingPlan plan)
        {
            _jobs.Rows.Clear();
            foreach (var job in plan.Jobs)
            {
                var index = _jobs.Rows.Add(
                    job.PersonName,
                    job.Employer.Length == 0 ? "(none)" : job.Employer,
                    job.Frequency,
                    job.RemainingPeriods,
                    job.ProjectedWages,
                    job.WithholdingKnown ? job.YearToDateWithheld.ToString("c2") : "Unknown",
                    job.OnFileText,
                    job.RestOfYearText,
                    job.FullYearText);
                var row = _jobs.Rows[index];
                row.Tag = job.Key;
                row.Cells["Wages"].ToolTipText = job.WageDetail;
            }
        }

        private void SaveRecommendations(bool restOfYear)
        {
            if (_plan is null)
                return;

            var today = _today().Date;
            var note = restOfYear
                ? $"Rest of {_plan.TaxYear}. Replace this W-4 in January."
                : $"Full year at {_plan.TaxYear} income. Check the brackets again next January.";
            var saved = 0;
            var notes = new List<string>();
            foreach (var job in _plan.Jobs)
            {
                var include = restOfYear ? job.ReviseThisYear : job.ReviseForFullYear;
                if (!include)
                {
                    if ((job.ProjectedWages > 0m || job.RemainingPeriods > 0) && (job.PersonId == Guid.Empty || job.Employer.Length == 0))
                        notes.Add($"{job.PersonName} needs a person and an employer before a W-4 can be saved.");
                    continue;
                }

                var election = restOfYear ? job.RestOfYear : job.FullYear;
                if (job.HasOnFile && election.Matches(job.OnFile))
                {
                    notes.Add($"{job.PersonName} at {job.Employer} already matches.");
                    continue;
                }

                var existing = _withholding.GetForms().FirstOrDefault(form =>
                    form.PersonId == job.PersonId
                    && string.Equals(form.Employer.Trim(), job.Employer, StringComparison.OrdinalIgnoreCase)
                    && form.EffectiveDate.Date == today
                    && form.Notes == note);
                var formToSave = existing ?? new FormW4();
                formToSave.PersonId = job.PersonId;
                formToSave.Employer = job.Employer;
                formToSave.EffectiveDate = today;
                formToSave.FilingStatus = election.FilingStatus;
                formToSave.MultipleJobs = election.MultipleJobs;
                formToSave.Credits = election.Credits;
                formToSave.OtherIncome = election.OtherIncome;
                formToSave.Deductions = election.Deductions;
                formToSave.ExtraWithholding = election.ExtraWithholding;
                formToSave.Notes = note;
                _withholding.Save(formToSave);
                saved++;
            }

            BindForms();
            Recalculate();
            var summary = saved == 0
                ? "Nothing new to save."
                : $"Saved {saved} W-4{(saved == 1 ? "" : "s")} dated {today:d}.";
            if (notes.Count > 0)
                summary += " " + string.Join(" ", notes);
            _saveStatus.Text = summary;
        }

        private void BindForms()
        {
            var names = _people.GetAll().ToDictionary(person => person.Id, person => person.Name);
            var rows = _withholding.GetForms().Select(form => new FormRow
            {
                Id = form.Id,
                EffectiveDate = form.EffectiveDate,
                Person = names.TryGetValue(form.PersonId, out var name) ? name : "",
                Employer = form.Employer,
                Status = FilingStatuses.Label(form.FilingStatus),
                Step2 = form.MultipleJobs ? "Checked" : "",
                Credits = form.Credits,
                OtherIncome = form.OtherIncome,
                Deductions = form.Deductions,
                ExtraWithholding = form.ExtraWithholding,
                Notes = form.Notes
            }).ToList();
            _forms.DataSource = rows;
        }

        private void AddForm()
        {
            using var dialog = new FormW4Dialog(_withholding, _people, null, _people.GetAll(), income: _income);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            BindForms();
            Recalculate();
        }

        private void EditForm()
        {
            if (_forms.CurrentRow?.DataBoundItem is not FormRow row)
                return;
            var existing = _withholding.Get(row.Id);
            if (existing is null)
                return;
            using var dialog = new FormW4Dialog(_withholding, _people, existing, _people.GetAll(), income: _income);
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;
            BindForms();
            Recalculate();
        }

        private void DeleteForm()
        {
            if (_forms.CurrentRow?.DataBoundItem is not FormRow row)
                return;
            var answer = MessageBox.Show(
                this,
                $"Delete the {row.EffectiveDate:d} W-4 for {row.Person} at {row.Employer}?",
                Text,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
                return;
            _withholding.Delete(row.Id);
            BindForms();
            Recalculate();
        }

        private FilingStatus SelectedStatus() =>
            _status.SelectedItem is StatusChoice choice ? choice.Status : FilingStatus.MarriedFilingJointly;

        private void SelectStatus(FilingStatus status)
        {
            for (var i = 0; i < _status.Items.Count; i++)
            {
                if (_status.Items[i] is StatusChoice choice && choice.Status == status)
                {
                    _status.SelectedIndex = i;
                    return;
                }
            }

            _status.SelectedIndex = 0;
        }

        private PayFrequency SelectedFrequency() =>
            _defaultFrequency.SelectedItem is PayChoice choice ? choice.Frequency : PayFrequency.Biweekly;

        private static StatusChoice Choice(FilingStatus status) => new(status, FilingStatuses.Label(status));

        private static Color BalanceColor(decimal balance)
        {
            if (balance > 1m)
                return Color.FromArgb(140, 32, 32);
            if (balance < -1m)
                return Color.FromArgb(20, 110, 50);
            return Color.FromArgb(32, 32, 32);
        }

        private void Section(TableLayoutPanel table, string text)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var row = table.RowCount++;
            var label = new Label
            {
                Text = text,
                AutoSize = true,
                Font = _boldFont,
                Margin = new Padding(0, table.RowCount == 1 ? 0 : 10, 0, 4)
            };
            table.Controls.Add(label, 0, row);
            table.SetColumnSpan(label, 2);
        }

        private static void AddRow(TableLayoutPanel table, string caption, Control field)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var row = table.RowCount++;
            table.Controls.Add(new Label
            {
                Text = caption,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 6)
            }, 0, row);
            field.Dock = DockStyle.Fill;
            field.Margin = new Padding(0, 2, 0, 2);
            if (field.MinimumSize.Height < 28)
                field.MinimumSize = new Size(120, 28);
            table.Controls.Add(field, 1, row);
        }

        private static TableLayoutPanel Rows()
        {
            var table = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Margin = new Padding(0, 0, 12, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            return table;
        }

        private static DataGridView Grid(string name)
        {
            var grid = new DataGridView
            {
                Name = name,
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells
            };
            DataGridViewUtil.EnableDoubleBuffering(grid);
            return grid;
        }

        private static DataGridViewTextBoxColumn TextColumn(string property, string header, string format) => new()
        {
            DataPropertyName = property,
            HeaderText = header,
            Name = property,
            DefaultCellStyle = { Format = format }
        };

        private static DataGridViewTextBoxColumn MoneyColumn(string property, string header)
        {
            var column = TextColumn(property, header, "c2");
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            return column;
        }

        private static void Set(NumericUpDown input, decimal amount)
        {
            if (amount < input.Minimum)
                amount = input.Minimum;
            if (amount > input.Maximum)
                amount = input.Maximum;
            input.Value = amount;
        }

        private static NumericUpDown MoneyInput(string name) => new()
        {
            Name = name,
            DecimalPlaces = 2,
            Minimum = 0,
            Maximum = 10_000_000m,
            Increment = 100m,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right
        };

        private static NumericUpDown ReadOnlyMoney(string name)
        {
            var input = MoneyInput(name);
            input.ReadOnly = true;
            input.TabStop = false;
            input.Increment = 0;
            return input;
        }

        private static NumericUpDown ReadOnlySigned(string name)
        {
            var input = ReadOnlyMoney(name);
            input.Minimum = -10_000_000m;
            return input;
        }

        private sealed class StatusChoice(FilingStatus status, string label)
        {
            public FilingStatus Status { get; } = status;
            public override string ToString() => Label;
            private string Label { get; } = label;
        }

        private sealed class PayChoice(PayFrequency frequency, string label)
        {
            public PayFrequency Frequency { get; } = frequency;
            public string Label { get; } = label;
            public override string ToString() => Label;
        }

        private sealed class FormRow
        {
            public Guid Id { get; init; }
            public DateTime EffectiveDate { get; init; }
            public string Person { get; init; } = "";
            public string Employer { get; init; } = "";
            public string Status { get; init; } = "";
            public string Step2 { get; init; } = "";
            public decimal Credits { get; init; }
            public decimal OtherIncome { get; init; }
            public decimal Deductions { get; init; }
            public decimal ExtraWithholding { get; init; }
            public string Notes { get; init; } = "";
        }
    }
}
