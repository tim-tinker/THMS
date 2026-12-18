namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareClaimDialog : Form
    {
        private readonly DateTimePicker _serviceDate = new() { Name = "ServiceDate", Format = DateTimePickerFormat.Short };
        private readonly ThmsTextBox _patient = new() { Name = "Patient" };
        private readonly ThmsTextBox _provider = new() { Name = "Provider" };
        private readonly ThmsTextBox _status = new() { Name = "Status", Text = "Processed" };
        private readonly NumericUpDown _billed;
        private readonly NumericUpDown _planPaid;
        private readonly NumericUpDown _responsibility;

        public CareClaimDialog(DateTime serviceDate, string patient)
        {
            _serviceDate.Value = serviceDate.Date;
            _patient.Text = patient;
            _billed = Amount("Billed");
            _planPaid = Amount("PlanPaid");
            _responsibility = Amount("PatientResponsibility");
            Text = "Add claim";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(480, 360);

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(stack, "Service date", _serviceDate);
            Add(stack, "Patient", _patient);
            Add(stack, "Provider", _provider);
            Add(stack, "Status", _status);
            Add(stack, "Billed", _billed);
            Add(stack, "Plan paid", _planPaid);
            Add(stack, "Patient responsibility", _responsibility);
            Load += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();
            FontChanged += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var save = new ThmsButton { Text = "Add", Name = "Add" };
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

        public DateTime ServiceDate => _serviceDate.Value.Date;
        public string Patient => _patient.Text.Trim();
        public string Provider => _provider.Text.Trim();
        public string Status => _status.Text.Trim();
        public decimal Billed => _billed.Value;
        public decimal PlanPaid => _planPaid.Value;
        public decimal PatientResponsibility => _responsibility.Value;

        private void OnSave()
        {
            if (Patient.Length == 0)
            {
                MessageBox.Show(this, "Patient is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (Provider.Length == 0)
            {
                MessageBox.Show(this, "Provider is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
        }

        private static NumericUpDown Amount(string name)
        {
            var input = CareUncoveredDialog.MoneyInput(name);
            input.Minimum = 0;
            input.Value = 0;
            return input;
        }

        private int LabelColumnWidth()
        {
            var text = TextRenderer.MeasureText(
                "Patient responsibility",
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
