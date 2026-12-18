using THMS.Domain.Finance.Income;
using THMS.Domain.Household;
using THMS.Logic.Orchestrators;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class Form1099RDialog : Form
    {
        private readonly IncomeOrchestrator _income;
        private readonly Form1099R _form;
        private readonly PersonField _person;
        private readonly NumericUpDown _taxYear = Year("TaxYear");
        private readonly ThmsTextBox _payer = new() { Name = "Payer", MaxLength = 120 };
        private readonly NumericUpDown _gross = Money("GrossDistribution");
        private readonly NumericUpDown _taxable = Money("TaxableAmount");
        private readonly CheckBox _notDetermined = new()
        {
            Name = "TaxableAmountNotDetermined",
            Text = "Box 2b  Taxable amount not determined",
            AutoSize = true
        };
        private readonly NumericUpDown _withheld = Money("FederalIncomeTaxWithheld");
        private readonly ThmsTextBox _code = new() { Name = "DistributionCode", MaxLength = 20 };

        public Form1099RDialog(
            IncomeOrchestrator income,
            Form1099R? existing,
            int? taxYear = null,
            string? payer = null,
            IReadOnlyList<HouseholdPerson>? people = null,
            Guid? personId = null,
            HouseholdPersonOrchestrator? peopleStore = null)
        {
            _income = income;
            _person = new PersonField(peopleStore, people, Guid.Empty);
            var person = existing is not null && existing.PersonId != Guid.Empty
                ? existing.PersonId
                : personId ?? Guid.Empty;
            _form = existing is null
                ? new Form1099R
                {
                    TaxYear = taxYear ?? DateTime.Today.Year - 1,
                    Payer = payer?.Trim() ?? "",
                    PersonId = person
                }
                : new Form1099R
                {
                    Id = existing.Id,
                    CreatedOn = existing.CreatedOn,
                    TaxYear = existing.TaxYear,
                    Payer = existing.Payer,
                    PersonId = person,
                    GrossDistribution = existing.GrossDistribution,
                    TaxableAmount = existing.TaxableAmount,
                    TaxableAmountNotDetermined = existing.TaxableAmountNotDetermined,
                    FederalIncomeTaxWithheld = existing.FederalIncomeTaxWithheld,
                    DistributionCode = existing.DistributionCode
                };

            Text = existing is null ? "Add 1099-R" : "Edit 1099-R";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            var captions = new[]
            {
                "Person",
                "Tax year",
                "Payer's name",
                "Box 1  Gross distribution",
                "Box 2a  Taxable amount",
                "Box 4  Federal income tax withheld",
                "Box 7  Distribution code"
            };
            const int valueWidth = 360;
            var labelWidth = captions.Max(text => TextRenderer.MeasureText(text, Font).Width) + 20;
            var fitWidth = labelWidth + valueWidth + 40;
            ClientSize = new Size(fitWidth, 560);
            var frameWidth = Width - ClientSize.Width;
            var frameHeight = Height - ClientSize.Height;
            MinimumSize = new Size(fitWidth + frameWidth, 560 + frameHeight);
            ClientSize = new Size(fitWidth + 80, 560);

            _person.SelectPerson(_form.PersonId);
            _taxYear.Value = Math.Clamp(_form.TaxYear, (int)_taxYear.Minimum, (int)_taxYear.Maximum);
            _payer.Text = _form.Payer;
            Set(_gross, _form.GrossDistribution);
            Set(_taxable, _form.TaxableAmount);
            _notDetermined.Checked = _form.TaxableAmountNotDetermined;
            Set(_withheld, _form.FederalIncomeTaxWithheld);
            _code.Text = _form.DistributionCode;

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
                ColumnCount = 2,
                Padding = new Padding(20, 16, 20, 8)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, valueWidth));

            AddRow(stack, "Person", _person);
            FitRow(stack, _person);
            AddRow(stack, "Tax year", _taxYear);
            AddRow(stack, "Payer's name", _payer);
            AddRow(stack, "Box 1  Gross distribution", _gross);
            AddRow(stack, "Box 2a  Taxable amount", _taxable);
            AddRow(stack, "", _notDetermined);
            AddRow(stack, "Box 4  Federal income tax withheld", _withheld);
            AddRow(stack, "Box 7  Distribution code", _code);
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            stack.RowCount = stack.RowStyles.Count;
            while (stack.RowStyles.Count > stack.RowCount)
                stack.RowStyles.RemoveAt(stack.RowStyles.Count - 1);
            Shown += (_, _) =>
            {
                FitRow(stack, _person);
                _payer.SelectionStart = 0;
                _payer.SelectionLength = 0;
            };

            var cancel = new ThmsButton { Text = "Cancel", Name = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Save", Name = "Save" };
            save.Click += (_, _) => OnSave();
            AcceptButton = save;
            CancelButton = cancel;
            save.Margin = new Padding(0, 0, 12, 0);
            cancel.Margin = new Padding(12, 0, 0, 0);
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(28, 20, 28, 28)
            };
            buttons.Height = Math.Max(save.PreferredSize.Height, cancel.PreferredSize.Height)
                + buttons.Padding.Vertical
                + save.Margin.Vertical;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);

            Controls.Add(stack);
            Controls.Add(buttons);
        }

        public Guid FormId => _form.Id;

        private void OnSave()
        {
            try
            {
                _form.PersonId = _person.Resolve();
                _form.TaxYear = (int)_taxYear.Value;
                _form.Payer = _payer.Text;
                _form.GrossDistribution = _gross.Value;
                _form.TaxableAmount = _taxable.Value;
                _form.TaxableAmountNotDetermined = _notDetermined.Checked;
                _form.FederalIncomeTaxWithheld = _withheld.Value;
                _form.DistributionCode = _code.Text;
                _income.Save(_form);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static void AddRow(TableLayoutPanel stack, string caption, Control value)
        {
            var row = stack.RowCount;
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            stack.RowCount = stack.RowStyles.Count;
            while (stack.RowStyles.Count > stack.RowCount)
                stack.RowStyles.RemoveAt(stack.RowStyles.Count - 1);
            stack.RowStyles[row] = new RowStyle(SizeType.Absolute, 40);

            stack.Controls.Add(new Label
            {
                Text = caption,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 12, 0)
            }, 0, row);
            value.Dock = DockStyle.None;
            value.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            value.Margin = new Padding(0, 4, 0, 4);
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

        private static void Set(NumericUpDown input, decimal amount) =>
            input.Value = Math.Clamp(amount, input.Minimum, input.Maximum);

        private static NumericUpDown Year(string name) => new()
        {
            Name = name,
            DecimalPlaces = 0,
            Minimum = 1950,
            Maximum = 2100,
            Increment = 1,
            TextAlign = HorizontalAlignment.Right,
            MinimumSize = new Size(120, 28)
        };

        private static NumericUpDown Money(string name) => new()
        {
            Name = name,
            DecimalPlaces = 2,
            Minimum = 0,
            Maximum = 10_000_000m,
            Increment = 100m,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right,
            MinimumSize = new Size(120, 28)
        };
    }
}
