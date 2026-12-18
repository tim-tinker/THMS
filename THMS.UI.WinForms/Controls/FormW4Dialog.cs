using THMS.Domain.Finance.Income;
using THMS.Domain.Finance.Planning;
using THMS.Domain.Household;
using THMS.Logic.Finance.Income;
using THMS.Logic.Finance.Planning;
using THMS.Logic.Orchestrators;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class FormW4Dialog : Form
    {
        private readonly WithholdingOrchestrator _withholding;
        private readonly HouseholdPersonOrchestrator? _people;
        private readonly IncomeOrchestrator? _income;
        private readonly IReadOnlyList<HouseholdPerson>? _seededPeople;
        private readonly FormW4 _form;
        private readonly PersonField _person;
        private readonly ComboBox _employer = new()
        {
            Name = "Employer",
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        private readonly DateTimePicker _effective = new()
        {
            Name = "EffectiveDate",
            Format = DateTimePickerFormat.Short
        };
        private readonly ComboBox _status = new() { DropDownStyle = ComboBoxStyle.DropDownList, Name = "FilingStatus" };
        private readonly CheckBox _multipleJobs = new()
        {
            Name = "MultipleJobs",
            Text = "Step 2  Multiple jobs or spouse works",
            AutoSize = true
        };
        private readonly NumericUpDown _credits = Money("Credits");
        private readonly NumericUpDown _otherIncome = Money("OtherIncome");
        private readonly NumericUpDown _deductions = Money("Deductions");
        private readonly NumericUpDown _extra = Money("ExtraWithholding");
        private readonly ThmsTextBox _notes = new()
        {
            Name = "Notes",
            MaxLength = 500,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical
        };

        public FormW4Dialog(
            WithholdingOrchestrator withholding,
            HouseholdPersonOrchestrator? people,
            FormW4? existing,
            IReadOnlyList<HouseholdPerson>? seededPeople = null,
            Guid? personId = null,
            string? employer = null,
            IncomeOrchestrator? income = null)
        {
            _withholding = withholding;
            _people = people;
            _income = income;
            _seededPeople = seededPeople;
            var person = existing is not null && existing.PersonId != Guid.Empty
                ? existing.PersonId
                : personId ?? Guid.Empty;
            _form = existing is null
                ? new FormW4
                {
                    PersonId = person,
                    Employer = employer?.Trim() ?? "",
                    EffectiveDate = DateTime.Today
                }
                : new FormW4
                {
                    Id = existing.Id,
                    CreatedOn = existing.CreatedOn,
                    PersonId = person,
                    Employer = existing.Employer,
                    EffectiveDate = existing.EffectiveDate,
                    FilingStatus = existing.FilingStatus,
                    MultipleJobs = existing.MultipleJobs,
                    Credits = existing.Credits,
                    OtherIncome = existing.OtherIncome,
                    Deductions = existing.Deductions,
                    ExtraWithholding = existing.ExtraWithholding,
                    Notes = existing.Notes
                };
            _person = new PersonField(people, seededPeople, _form.PersonId);

            Text = existing is null ? "Add W-4" : "Edit W-4";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(760, 560);
            MinimumSize = new Size(680, 560);

            _status.Items.AddRange(new object[]
            {
                new StatusChoice(FilingStatus.MarriedFilingJointly, FilingStatuses.Label(FilingStatus.MarriedFilingJointly)),
                new StatusChoice(FilingStatus.Single, FilingStatuses.Label(FilingStatus.Single)),
                new StatusChoice(FilingStatus.MarriedFilingSeparately, FilingStatuses.Label(FilingStatus.MarriedFilingSeparately)),
                new StatusChoice(FilingStatus.HeadOfHousehold, FilingStatuses.Label(FilingStatus.HeadOfHousehold))
            });
            SelectStatus(_form.FilingStatus);
            _person.PersonChanged += (_, _) => FillEmployers(keep: true);
            FillEmployers(keep: false);
            _effective.Value = _form.EffectiveDate.Year < 1950 ? DateTime.Today : _form.EffectiveDate;
            _multipleJobs.Checked = _form.MultipleJobs;
            Set(_credits, _form.Credits);
            Set(_otherIncome, _form.OtherIncome);
            Set(_deductions, _form.Deductions);
            Set(_extra, _form.ExtraWithholding);
            _notes.Text = _form.Notes;

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(20, 16, 20, 8)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
            AddRow(stack, "Person", _person, _person.Height, fill: false);
            FitRow(stack, _person);
            AddRow(stack, "Employer", _employer, 40);
            AddRow(stack, "Effective date", _effective, 40);
            AddRow(stack, "Step 1  Filing status", _status, 40);
            AddRow(stack, "", _multipleJobs, 36);
            AddRow(stack, "Step 3  Dependents and other credits", _credits, 40);
            AddRow(stack, "Step 4(a)  Other income", _otherIncome, 40);
            AddRow(stack, "Step 4(b)  Deductions", _deductions, 40);
            AddRow(stack, "Step 4(c)  Extra withholding each paycheck", _extra, 40);
            AddRow(stack, "Notes", _notes, 88);

            var cancel = new ThmsButton { Text = "Cancel", Name = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Save", Name = "Save" };
            save.Click += (_, _) => OnSave();
            AcceptButton = save;
            CancelButton = cancel;
            var buttons = new FlowLayoutPanel
            {
                Name = "Buttons",
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(28, 20, 28, 28)
            };
            save.Margin = new Padding(0, 0, 12, 0);
            cancel.Margin = new Padding(12, 0, 0, 0);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            var buttonHeight = Math.Max(save.PreferredSize.Height, cancel.PreferredSize.Height);
            var barHeight = buttonHeight + buttons.Padding.Vertical + save.Margin.Vertical;
            var extra = barHeight - 60;
            buttons.Height = barHeight;
            if (extra > 0)
            {
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + extra);
                MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + extra);
            }

            Controls.Add(stack);
            Controls.Add(buttons);
            Shown += (_, _) => FitRow(stack, _person);
        }

        public Guid FormId => _form.Id;

        private void OnSave()
        {
            try
            {
                _form.PersonId = _person.Resolve();
                _form.Employer = _employer.SelectedItem?.ToString()?.Trim() ?? "";
                _form.EffectiveDate = _effective.Value.Date;
                _form.FilingStatus = SelectedStatus();
                _form.MultipleJobs = _multipleJobs.Checked;
                _form.Credits = _credits.Value;
                _form.OtherIncome = _otherIncome.Value;
                _form.Deductions = _deductions.Value;
                _form.ExtraWithholding = _extra.Value;
                _form.Notes = _notes.Text;
                _withholding.Save(_form);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void FillEmployers(bool keep)
        {
            var keepName = keep ? _employer.Text : _form.Employer;
            var everyone = _people?.GetAll() ?? _seededPeople ?? [];
            var personId = _person.SelectedPersonId;
            var slips = _income?.GetPayslips() ?? [];
            var filed = _income?.GetFormW2s() ?? [];
            if (personId is Guid id)
                (slips, filed) = PersonIncome.ForSelection(slips, filed, id, everyone.Count, null);

            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Add(string? name)
            {
                var trimmed = name?.Trim() ?? "";
                if (trimmed.Length == 0 || names.ContainsKey(trimmed))
                    return;
                names[trimmed] = trimmed;
            }

            foreach (var name in PersonIncome.Employers(filed, slips))
                Add(name);
            foreach (var form in _withholding.GetForms())
            {
                if (personId is null || PersonIncome.BelongsTo(form.PersonId, personId.Value, everyone.Count))
                    Add(form.Employer);
            }

            Add(_form.Employer);

            _employer.BeginUpdate();
            try
            {
                _employer.Items.Clear();
                foreach (var name in names.Values.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
                    _employer.Items.Add(name);
            }
            finally
            {
                _employer.EndUpdate();
            }

            SelectEmployer(keepName);
        }

        private void SelectEmployer(string name)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                for (var i = 0; i < _employer.Items.Count; i++)
                {
                    if (string.Equals(_employer.Items[i]?.ToString(), name, StringComparison.OrdinalIgnoreCase))
                    {
                        _employer.SelectedIndex = i;
                        return;
                    }
                }
            }

            _employer.SelectedIndex = _employer.Items.Count == 1 ? 0 : -1;
        }

        private FilingStatus SelectedStatus() =>
            _status.SelectedItem is StatusChoice choice ? choice.Status : FilingStatus.Single;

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

        private static void AddRow(TableLayoutPanel stack, string caption, Control value, int height, bool fill = true)
        {
            var row = stack.RowCount;
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            stack.RowCount++;
            stack.Controls.Add(new Label
            {
                Text = caption,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 12, 0)
            }, 0, row);
            value.Margin = new Padding(0, 4, 0, 4);
            if (fill)
                value.Dock = DockStyle.Fill;
            else
            {
                value.Dock = DockStyle.None;
                value.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            }

            stack.Controls.Add(value, 1, row);
        }

        private static void FitRow(TableLayoutPanel stack, Control value)
        {
            var row = stack.GetRow(value);
            var needed = value.Height + value.Margin.Vertical;
            if (needed > stack.RowStyles[row].Height)
                stack.RowStyles[row].Height = needed;
            stack.PerformLayout();
        }

        private static void Set(NumericUpDown input, decimal amount)
        {
            if (amount < input.Minimum)
                amount = input.Minimum;
            if (amount > input.Maximum)
                amount = input.Maximum;
            input.Value = amount;
        }

        private static NumericUpDown Money(string name) => new()
        {
            Name = name,
            DecimalPlaces = 2,
            Minimum = 0,
            Maximum = 10_000_000m,
            Increment = 1m,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right
        };

        private sealed class StatusChoice(FilingStatus status, string label)
        {
            public FilingStatus Status { get; } = status;
            public override string ToString() => Label;
            private string Label { get; } = label;
        }
    }
}
