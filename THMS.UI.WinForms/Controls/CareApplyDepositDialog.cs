using THMS.Logic.ViewModels.HealthCare;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareApplyDepositDialog : Form
    {
        private readonly DataGridView _grid = new() { Name = "ReadyActivities" };
        private readonly NumericUpDown _amount = CareUncoveredDialog.MoneyInput("Amount");
        private readonly decimal _unaccounted;

        public CareApplyDepositDialog(IReadOnlyList<CareQueueRow> ready, decimal unaccounted)
        {
            _unaccounted = unaccounted;
            Text = "Apply to activity";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(720, 420);
            MinimumSize = new Size(560, 320);

            var header = new Label
            {
                Name = "Unaccounted",
                AutoSize = true,
                Dock = DockStyle.Top,
                Padding = new Padding(8, 8, 8, 4),
                Text = $"Unaccounted {unaccounted:c2}. Choose an activity and the amount of this deposit to apply."
            };

            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.AutoGenerateColumns = false;
            _grid.RowHeadersVisible = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.None;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.Dock = DockStyle.Fill;
            DataGridViewUtil.EnableDoubleBuffering(_grid);
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.Columns.AddRange(
                TextColumn(nameof(CareQueueRow.Date), "Date", "d"),
                TextColumn(nameof(CareQueueRow.Person), "Person", null),
                TextColumn(nameof(CareQueueRow.Description), "Description", null),
                TextColumn(nameof(CareQueueRow.Amount), "Ready", "c2"));
            _grid.Columns[nameof(CareQueueRow.Description)]!.FillWeight = 240;
            foreach (DataGridViewColumn column in _grid.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.DataSource = ready.ToList();
            _grid.SelectionChanged += (_, _) => LimitAmount();
            _grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    AcceptApply();
            };

            var amountRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(8, 8, 8, 0)
            };
            amountRow.Controls.Add(new Label
            {
                Text = "Amount",
                AutoSize = true,
                Margin = new Padding(0, 6, 8, 0),
                UseMnemonic = false
            });
            _amount.Width = 120;
            amountRow.Controls.Add(_amount);

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel, Name = "Cancel" };
            var apply = new ThmsButton { Text = "Apply", Name = "Apply" };
            apply.Click += (_, _) => AcceptApply();
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(8, 8, 8, 8)
            };
            buttons.Height = Math.Max(apply.PreferredSize.Height, cancel.PreferredSize.Height) + buttons.Padding.Vertical;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(apply);

            Controls.Add(_grid);
            Controls.Add(amountRow);
            Controls.Add(buttons);
            Controls.Add(header);
            AcceptButton = apply;
            CancelButton = cancel;
            Shown += (_, _) => LimitAmount();
        }

        public Guid ActivityId { get; private set; }
        public decimal Amount => _amount.Value;

        private void LimitAmount()
        {
            var row = Selected();
            var cap = row is null ? 0.01m : Math.Min(_unaccounted, row.Amount);
            cap = Math.Max(0.01m, decimal.Round(cap, 2, MidpointRounding.AwayFromZero));
            _amount.Value = _amount.Minimum;
            _amount.Maximum = cap;
            _amount.Value = cap;
        }

        private void AcceptApply()
        {
            if (Selected() is not CareQueueRow row)
            {
                MessageBox.Show(this, "Choose an activity.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ActivityId = row.ActivityId;
            DialogResult = DialogResult.OK;
        }

        private CareQueueRow? Selected() => _grid.CurrentRow?.DataBoundItem as CareQueueRow;

        private static DataGridViewTextBoxColumn TextColumn(string property, string header, string? format) => new()
        {
            DataPropertyName = property,
            HeaderText = header,
            Name = property,
            ReadOnly = true,
            FillWeight = 80,
            DefaultCellStyle = new DataGridViewCellStyle { Format = format ?? "" }
        };
    }
}
