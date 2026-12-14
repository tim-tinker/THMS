using THMS.Domain.HealthCare;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareClaimColumnMapDialog : Form
    {
        private readonly CareClaimSheet _sheet;
        private readonly ComboBox _date = new() { Name = "ServiceDate", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _patient = new() { Name = "Patient", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _provider = new() { Name = "Provider", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _status = new() { Name = "Status", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _billed = new() { Name = "Billed", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _planPaid = new() { Name = "PlanPaid", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _responsibility = new() { Name = "PatientResponsibility", DropDownStyle = ComboBoxStyle.DropDownList };

        public CareClaimColumnMap Map { get; private set; }

        public CareClaimColumnMapDialog(CareClaimSheet sheet, CareClaimColumnMap current)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            ArgumentNullException.ThrowIfNull(current);
            _sheet = sheet;
            Map = current;
            Text = "Import claims";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(980, 680);
            MinimumSize = new Size(760, 520);

            Fill(_date, current.ServiceDateColumn);
            Fill(_patient, current.PatientColumn);
            Fill(_provider, current.ProviderColumn);
            Fill(_status, current.StatusColumn);
            Fill(_billed, current.BilledColumn);
            Fill(_planPaid, current.PlanPaidColumn);
            Fill(_responsibility, current.PatientResponsibilityColumn);

            var mapping = new TableLayoutPanel
            {
                Name = "ClaimMapping",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 8,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
                Padding = new Padding(16, 12, 16, 8)
            };
            mapping.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            mapping.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var i = 0; i < mapping.RowCount; i++)
                mapping.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var intro = new Label
            {
                Name = "ImportInstructions",
                Text = "Map the file's column headings to the claim. These headings are remembered, so the next file with the same headings comes back filled in.",
                AutoSize = true,
                MaximumSize = new Size(900, 0),
                Margin = new Padding(0, 0, 0, 8),
                UseMnemonic = false
            };
            mapping.Controls.Add(intro, 0, 0);
            mapping.SetColumnSpan(intro, 2);
            Add(mapping, 1, "Service date", _date);
            Add(mapping, 2, "Patient", _patient);
            Add(mapping, 3, "Provider", _provider);
            Add(mapping, 4, "Status", _status);
            Add(mapping, 5, "Billed", _billed);
            Add(mapping, 6, "Plan paid", _planPaid);
            Add(mapping, 7, "Patient responsibility", _responsibility);
            Load += (_, _) => mapping.ColumnStyles[0].Width = LabelColumnWidth();
            FontChanged += (_, _) => mapping.ColumnStyles[0].Width = LabelColumnWidth();

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var continueButton = new ThmsButton { Text = "Continue", Name = "Continue" };
            continueButton.Click += (_, _) => OnContinue();
            AcceptButton = continueButton;
            CancelButton = cancel;
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Padding = new Padding(16, 8, 16, 16)
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(continueButton);

            var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 0, 16, 0) };
            var caption = new Label
            {
                Text = "File contents",
                Dock = DockStyle.Top,
                Height = 24,
                TextAlign = ContentAlignment.BottomLeft
            };
            var grid = new DataGridView
            {
                Name = "ClaimFile",
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false
            };
            DataGridViewUtil.EnableDoubleBuffering(grid);
            foreach (var header in sheet.Headers)
            {
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = header,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                });
            }

            foreach (var row in sheet.Rows)
            {
                var values = new object[sheet.Headers.Count];
                for (var i = 0; i < values.Length; i++)
                    values[i] = i < row.Cells.Count ? row.Cells[i] : "";
                grid.Rows.Add(values);
            }

            host.Controls.Add(grid);
            host.Controls.Add(caption);
            Controls.Add(host);
            Controls.Add(buttons);
            Controls.Add(mapping);
        }

        private void OnContinue()
        {
            var map = new CareClaimColumnMap
            {
                HeaderKey = CareClaimColumnMapping.HeaderKey(_sheet.Headers),
                ServiceDateColumn = Selected(_date),
                PatientColumn = Selected(_patient),
                ProviderColumn = Selected(_provider),
                StatusColumn = Selected(_status),
                BilledColumn = Selected(_billed),
                PlanPaidColumn = Selected(_planPaid),
                PatientResponsibilityColumn = Selected(_responsibility)
            };
            var error = CareClaimColumnMapping.Validate(_sheet.Headers, map);
            if (error is not null)
            {
                MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Map = map;
            DialogResult = DialogResult.OK;
            Close();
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

        private void Fill(ComboBox box, string selected)
        {
            box.Items.Clear();
            foreach (var header in _sheet.Headers)
                box.Items.Add(header);
            box.SelectedIndex = CareClaimColumnMapping.ColumnIndex(_sheet.Headers, selected);
            box.Dock = DockStyle.None;
            box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            box.Margin = new Padding(0, 4, 0, 4);
        }

        private static string Selected(ComboBox box) =>
            box.SelectedItem as string ?? "";

        private static void Add(TableLayoutPanel stack, int row, string label, Control editor)
        {
            var caption = new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 8, 12, 4),
                UseMnemonic = false
            };
            stack.Controls.Add(caption, 0, row);
            stack.Controls.Add(editor, 1, row);
        }
    }
}
