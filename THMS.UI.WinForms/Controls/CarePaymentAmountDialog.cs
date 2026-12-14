namespace THMS.UI.WinForms.Controls
{
    internal sealed class CarePaymentAmountDialog : Form
    {
        private readonly NumericUpDown _amount;

        public CarePaymentAmountDialog(
            DateTime? date,
            string account,
            string description,
            decimal? transactionAmount,
            decimal applied,
            decimal appliedByOthers = 0)
        {
            Text = "Payment";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(560, 340);

            _amount = CareUncoveredDialog.MoneyInput("Amount", signed: true);
            var room = CareAmountLimit.Apply(_amount, transactionAmount, appliedByOthers, applied, out var note);

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddValue(stack, "Date", date is DateTime when ? when.ToString("d") : "");
            AddValue(stack, "Account", account);
            AddValue(stack, "Description", description);
            AddValue(stack, "Transaction", transactionAmount?.ToString("c2") ?? "");
            AddEditor(stack, "Amount to apply", _amount);
            AddValue(stack, "Left", note, "LeftToApply");
            Load += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();
            FontChanged += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Save", Name = "Save", Enabled = room };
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

        public decimal Amount => _amount.Value;

        private void OnSave()
        {
            if (!_amount.Enabled || _amount.Value == 0)
            {
                MessageBox.Show(this, "Nothing left to apply. Other activities already use this charge.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
        }

        private int LabelColumnWidth()
        {
            var text = TextRenderer.MeasureText(
                "Amount to apply",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return text + 28;
        }

        private static void AddValue(TableLayoutPanel stack, string label, string value, string? name = null)
        {
            var row = stack.RowCount;
            stack.RowCount++;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(Caption(label == "Left" ? "" : label), 0, row);
            stack.Controls.Add(new Label
            {
                Name = name ?? label.Replace(" ", ""),
                Text = value,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 0, 4),
                UseMnemonic = false
            }, 1, row);
        }

        private static void AddEditor(TableLayoutPanel stack, string label, Control editor)
        {
            var row = stack.RowCount;
            stack.RowCount++;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            editor.Dock = DockStyle.Top;
            editor.Margin = new Padding(0, 4, 0, 4);
            stack.Controls.Add(Caption(label), 0, row);
            stack.Controls.Add(editor, 1, row);
        }

        private static Label Caption(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 12, 4),
            UseMnemonic = false
        };
    }
}
