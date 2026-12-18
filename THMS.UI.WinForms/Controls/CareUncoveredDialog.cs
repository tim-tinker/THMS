namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareUncoveredDialog : Form
    {
        private readonly ThmsTextBox _description = new() { Name = "Description", MaxLength = 200 };
        private readonly NumericUpDown _amount = MoneyInput("Amount");

        public CareUncoveredDialog()
        {
            Text = "Uncovered expense";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(440, 180);

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(stack, "Description", _description);
            Add(stack, "Amount", _amount);

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Save", Name = "Save" };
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

        public string Description => _description.Text.Trim();
        public decimal Amount => _amount.Value;

        private void OnSave()
        {
            if (Description.Length == 0)
            {
                MessageBox.Show(this, "Description is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
        }

        internal static NumericUpDown MoneyInput(string name, bool signed = false) => new()
        {
            Name = name,
            DecimalPlaces = 2,
            Minimum = signed ? -1_000_000m : 0.01m,
            Maximum = 1_000_000m,
            Increment = 1,
            ThousandsSeparator = true,
            TextAlign = HorizontalAlignment.Right
        };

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
                Margin = new Padding(0, 8, 8, 4)
            }, 0, row);
            stack.Controls.Add(editor, 1, row);
        }
    }
}
