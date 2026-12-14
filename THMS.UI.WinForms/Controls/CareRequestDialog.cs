using THMS.Domain.Finance.Accounts;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareRequestDialog : Form
    {
        private readonly ComboBox _account = new() { Name = "Account", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly DateTimePicker _requested = new() { Name = "RequestedOn", Format = DateTimePickerFormat.Short };
        private readonly NumericUpDown _amount;
        private readonly IReadOnlyList<Account> _accounts;

        public CareRequestDialog(IReadOnlyList<Account> accounts, decimal ready)
        {
            _accounts = accounts;
            _requested.Value = DateTime.Today;
            _amount = CareUncoveredDialog.MoneyInput("Amount");
            _amount.Maximum = Math.Max(0.01m, ready);
            _amount.Value = Math.Min(_amount.Maximum, Math.Max(_amount.Minimum, ready));
            Text = "Request reimbursement";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(480, 240);

            foreach (var account in accounts.OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase))
                _account.Items.Add(account.Name ?? "");
            if (_account.Items.Count > 0)
                _account.SelectedIndex = 0;

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(stack, "Target Account", _account);
            Add(stack, "Requested", _requested);
            Add(stack, "Amount", _amount);
            Load += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();
            FontChanged += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Request", Name = "Request" };
            save.Click += (_, _) => OnSave();
            AcceptButton = save;
            CancelButton = cancel;
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(16, 8, 16, 16)
            };
            buttons.Height = Math.Max(save.PreferredSize.Height, cancel.PreferredSize.Height) + buttons.Padding.Vertical;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            Controls.Add(stack);
            Controls.Add(buttons);
        }

        public Guid AccountId { get; private set; }
        public DateTime RequestedOn => _requested.Value.Date;
        public decimal Amount => _amount.Value;

        private void OnSave()
        {
            if (_account.SelectedIndex < 0 || _account.SelectedIndex >= _accounts.Count)
            {
                MessageBox.Show(this, "Choose an account.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var ordered = _accounts.OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase).ToList();
            AccountId = ordered[_account.SelectedIndex].Id;
            DialogResult = DialogResult.OK;
        }

        private int LabelColumnWidth()
        {
            var text = TextRenderer.MeasureText(
                "Target Account",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return text + 28;
        }

        private static void Add(TableLayoutPanel stack, string label, Control editor)
        {
            var row = stack.RowCount;
            stack.RowCount++;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            editor.Dock = DockStyle.Top;
            editor.Margin = new Padding(0, 4, 0, 4);
            stack.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 12, 4),
                UseMnemonic = false
            }, 0, row);
            stack.Controls.Add(editor, 1, row);
        }
    }
}
