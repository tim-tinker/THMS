using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Transactions;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class MortgagePaymentDialog : Form
    {
        private readonly decimal _parentAmount;
        private readonly Guid? _fundingAccountId;
        private readonly ComboBox _mortgage = new() { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly NumericUpDown _loan = Money();
        private readonly NumericUpDown _escrow = Money();
        private readonly TableLayoutPanel _extras = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, Dock = DockStyle.Top };
        private readonly TableLayoutPanel _layout;
        private readonly FlowLayoutPanel _buttons;
        private readonly Label _remaining = new() { AutoSize = true };
        private readonly List<ExtraRow> _extraRows = [];
        private const int DialogWidth = 520;

        public List<SplitTransactionRow> Splits { get; private set; } = [];

        public MortgagePaymentDialog(
            decimal parentAmount,
            IReadOnlyList<Account> accounts,
            IReadOnlyList<SplitTransactionRow> existing,
            Guid? fundingAccountId)
        {
            _parentAmount = parentAmount;
            _fundingAccountId = fundingAccountId;
            Text = "Mortgage Payment";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var mortgages = accounts.OfType<MortgageAccount>().OrderBy(account => account.Name).ToList();
            _mortgage.DisplayMember = nameof(Account.Name);
            _mortgage.DataSource = mortgages;

            var (parts, mortgageId) = MortgagePayment.Read(existing);
            var loanParts = parts.Where(part => part.Sleeve == MortgageSleeve.Loan).ToList();
            var escrowParts = parts.Where(part => part.Sleeve == MortgageSleeve.Escrow).ToList();
            if (loanParts.Count > 0)
                _loan.Value = Clamp(_loan, loanParts[0].Amount);
            if (escrowParts.Count > 0)
                _escrow.Value = Clamp(_escrow, escrowParts[0].Amount);
            if (mortgageId != Guid.Empty)
            {
                var match = mortgages.FindIndex(account => account.Id == mortgageId);
                if (match >= 0)
                    _mortgage.SelectedIndex = match;
            }

            _layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Padding = new Padding(16, 16, 16, 8)
            };
            _layout.MinimumSize = new Size(DialogWidth, 0);
            _layout.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            AddRow(_layout, "Withdrawal", new Label
            {
                Text = parentAmount.ToString("c2"),
                AutoSize = true,
                Anchor = AnchorStyles.Left
            });
            AddRow(_layout, "Mortgage", _mortgage);
            AddRow(_layout, "Mortgage amount", _loan);
            AddRow(_layout, "Escrow amount", _escrow);

            var add = new ThmsButton { Text = "Add another", AutoSize = true };
            add.Click += (_, _) => AddExtra(0, MortgageSleeve.Loan);
            AddRow(_layout, "", add);

            _layout.Controls.Add(_extras, 0, _layout.RowCount);
            _layout.SetColumnSpan(_extras, 2);
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _layout.RowCount++;

            foreach (var part in loanParts.Skip(1).Concat(escrowParts.Skip(1)))
                AddExtra(part.Amount, part.Sleeve);

            var hint = new Label
            {
                Text = "Enter positive amounts. The mortgage amount is spending and reduces the amount owed. The escrow amount is set aside and is available for tax and insurance. Interest is entered on the mortgage, not here.",
                AutoSize = true,
                MaximumSize = new Size(DialogWidth - 48, 0),
                Margin = new Padding(0, 8, 0, 8)
            };
            _layout.Controls.Add(hint, 0, _layout.RowCount);
            _layout.SetColumnSpan(hint, 2);
            _layout.RowCount++;
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            AddRow(_layout, "Remaining", _remaining);

            var save = new ThmsButton { Text = "OK" };
            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            save.Click += (_, _) => OnSave();
            _buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 8, 0, 4),
                Padding = new Padding(0)
            };
            _buttons.Controls.Add(cancel);
            _buttons.Controls.Add(save);
            var buttonRow = _layout.RowCount++;
            _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _layout.Controls.Add(_buttons, 0, buttonRow);
            _layout.SetColumnSpan(_buttons, 2);

            Controls.Add(_layout);
            AcceptButton = save;
            CancelButton = cancel;
            _loan.ValueChanged += (_, _) => UpdateRemaining();
            _escrow.ValueChanged += (_, _) => UpdateRemaining();
            UpdateRemaining();
        }

        private void AddExtra(decimal amount, MortgageSleeve sleeve)
        {
            var money = Money();
            if (amount > 0)
                money.Value = Clamp(money, amount);
            var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            choice.Items.AddRange(["Loan", "Escrow"]);
            choice.SelectedIndex = sleeve == MortgageSleeve.Escrow ? 1 : 0;
            var remove = new ThmsButton { Text = "Remove", AutoSize = true };
            var row = new ExtraRow(money, choice);
            remove.Click += (_, _) =>
            {
                _extraRows.Remove(row);
                _extras.Controls.Remove(money);
                _extras.Controls.Remove(choice);
                _extras.Controls.Remove(remove);
                UpdateRemaining();
            };
            money.ValueChanged += (_, _) => UpdateRemaining();
            _extraRows.Add(row);
            _extras.Controls.Add(money);
            _extras.Controls.Add(choice);
            _extras.Controls.Add(remove);
            UpdateRemaining();
        }

        private void UpdateRemaining()
        {
            var entered = _loan.Value + _escrow.Value + _extraRows.Sum(row => row.Amount.Value);
            var remaining = Math.Abs(_parentAmount) - entered;
            _remaining.Text = remaining.ToString("c2");
            _remaining.ForeColor = Math.Abs(remaining) <= SplitTransactionMath.SumTolerance
                ? SystemColors.ControlText
                : Color.Firebrick;
        }

        private void OnSave()
        {
            if (_mortgage.SelectedItem is not MortgageAccount mortgage)
            {
                MessageBox.Show(this, "Choose the mortgage account.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var parts = new List<MortgagePaymentPart>
            {
                new(MortgageSleeve.Loan, _loan.Value),
                new(MortgageSleeve.Escrow, _escrow.Value)
            };
            parts.AddRange(_extraRows.Select(row => new MortgagePaymentPart(row.Sleeve, row.Amount.Value)));

            try
            {
                var splits = MortgagePayment.Build(
                    _parentAmount,
                    _fundingAccountId ?? Guid.Empty,
                    mortgage.Id,
                    parts);
                SplitTransactionValidator.Validate(_parentAmount, splits);
                Splits = splits;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static void AddRow(TableLayoutPanel layout, string label, Control field)
        {
            var row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 12, 8)
            }, 0, row);
            field.Dock = DockStyle.Left;
            field.Margin = new Padding(0, 4, 0, 4);
            if (field is NumericUpDown or ComboBox)
                field.Width = 180;
            layout.Controls.Add(field, 1, row);
        }

        private static decimal Clamp(NumericUpDown box, decimal amount) =>
            Math.Min(Math.Abs(amount), box.Maximum);

        private static NumericUpDown Money() => new()
        {
            DecimalPlaces = 2,
            Minimum = 0,
            Maximum = 100_000_000,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right,
            Width = 160
        };

        private sealed class ExtraRow(NumericUpDown amount, ComboBox sleeve)
        {
            public NumericUpDown Amount { get; } = amount;
            public MortgageSleeve Sleeve =>
                sleeve.SelectedIndex == 1 ? MortgageSleeve.Escrow : MortgageSleeve.Loan;
        }
    }
}
