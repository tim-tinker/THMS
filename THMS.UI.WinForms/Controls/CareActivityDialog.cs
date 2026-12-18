using THMS.Domain.HealthCare;
using THMS.Domain.Household;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareActivityDialog : Form
    {
        private readonly CareActivity _activity;
        private readonly ComboBox _person = new() { Name = "Person", DropDownStyle = ComboBoxStyle.DropDown };
        private readonly DateTimePicker _date = new() { Name = "OccurredOn", Format = DateTimePickerFormat.Short };
        private readonly ComboBox _kind = new() { Name = "Kind", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ThmsTextBox _description = new()
        {
            Name = "Description",
            AcceptsReturn = true,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            MinimumSize = new Size(280, 52)
        };
        private readonly CheckBox _noClaim = new() { Name = "NoClaimExpected", Text = "No claim expected", AutoSize = true };
        private bool _loading = true;

        public CareActivityDialog(CareActivity? existing, IReadOnlyList<HouseholdPerson> people, bool creating = false)
        {
            _activity = existing ?? new CareActivity { OccurredOn = DateTime.Today };
            Text = creating || existing is null ? "Add activity" : "Edit activity";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(720, 340);
            MinimumSize = new Size(560, 300);

            foreach (var person in people.OrderBy(person => person.Name, StringComparer.OrdinalIgnoreCase))
                _person.Items.Add(person.Name);
            _person.Text = _activity.PersonName;
            _date.Value = _activity.OccurredOn == default ? DateTime.Today : _activity.OccurredOn;
            foreach (CareActivityKind kind in Enum.GetValues<CareActivityKind>())
                _kind.Items.Add(kind);
            _kind.SelectedItem = _activity.Kind;
            _description.Text = _activity.Description;
            _noClaim.Checked = !_activity.ExpectsClaim;
            _kind.SelectionChangeCommitted += (_, _) =>
            {
                if (_loading)
                    return;
                if (_kind.SelectedItem is CareActivityKind.Pharmacy)
                    _noClaim.Checked = true;
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddRow(stack, "Person", _person);
            AddRow(stack, "Date", _date);
            AddRow(stack, "Type", _kind);
            AddRow(stack, "Description", _description, grow: true);
            Load += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();
            FontChanged += (_, _) => stack.ColumnStyles[0].Width = LabelColumnWidth();
            var checkRow = stack.RowCount;
            stack.RowCount++;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(_noClaim, 1, checkRow);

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
            _loading = false;
        }

        public CareActivity Activity => _activity;

        private void OnSave()
        {
            if (_person.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "Person is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_description.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "Description is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _activity.PersonName = _person.Text.Trim();
            _activity.OccurredOn = _date.Value.Date;
            _activity.Kind = _kind.SelectedItem is CareActivityKind kind ? kind : CareActivityKind.Medical;
            _activity.Description = _description.Text.Trim();
            _activity.ExpectsClaim = !_noClaim.Checked;
            DialogResult = DialogResult.OK;
        }

        private int LabelColumnWidth()
        {
            var text = TextRenderer.MeasureText(
                "Description",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            return text + 28;
        }

        private static void AddRow(TableLayoutPanel stack, string label, Control editor, bool grow = false)
        {
            var row = stack.RowCount;
            stack.RowCount++;
            stack.RowStyles.Add(grow
                ? new RowStyle(SizeType.Percent, 100)
                : new RowStyle(SizeType.AutoSize));
            editor.Dock = DockStyle.Fill;
            editor.Margin = new Padding(0, 4, 0, 4);
            stack.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = grow ? AnchorStyles.Left | AnchorStyles.Top : AnchorStyles.Left,
                Margin = new Padding(0, 8, 12, 4),
                UseMnemonic = false
            }, 0, row);
            stack.Controls.Add(editor, 1, row);
        }
    }
}
