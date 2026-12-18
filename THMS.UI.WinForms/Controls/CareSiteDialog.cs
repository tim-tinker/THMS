namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareSiteDialog : Form
    {
        private readonly ThmsTextBox _name = new() { Name = "SiteName" };
        private readonly ThmsTextBox _url = new() { Name = "Website" };

        public CareSiteDialog(string name, string url, string title)
        {
            _name.Text = name;
            _url.Text = url;
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(760, 180);

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Add(stack, "Name", _name);
            Add(stack, "Website", _url);
            Load += (_, _) =>
            {
                stack.ColumnStyles[0].Width = LabelColumnWidth();
                MinimumSize = SizeFromClientSize(ClientSize);
            };
            FontChanged += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();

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

        public string SiteName => _name.Text.Trim();
        public string Website => _url.Text.Trim();

        private void OnSave()
        {
            if (SiteName.Length == 0)
            {
                MessageBox.Show(this, "Name is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult = DialogResult.OK;
        }

        private int LabelColumnWidth()
        {
            var text = TextRenderer.MeasureText(
                "Website",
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
