using THMS.Domain.HealthCare;
using THMS.Logic.ViewModels.HealthCare;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class CareLinkActivityDialog : Form
    {
        public const int InitialDays = 5;
        public const int ExpandDays = 7;

        private readonly CareClaim _claim;
        private readonly List<CareActivityRow> _activities;
        private readonly DataGridView _grid = new() { Name = "ActivityChoices" };
        private readonly Label _range = new() { Name = "Range", AutoSize = true };
        private readonly ThmsButton _showMore = new() { Name = "ShowMore", Text = "Show more" };
        private readonly ThmsButton _link = new() { Name = "Link", Text = "Link" };
        private readonly ThmsButton _cancel = new() { Name = "Cancel", Text = "Cancel", DialogResult = DialogResult.Cancel };
        private int _days = InitialDays;

        public Guid? ActivityId { get; private set; }

        public CareLinkActivityDialog(CareClaim claim, IReadOnlyList<CareActivityRow> activities)
        {
            _claim = claim;
            _activities = activities.ToList();

            Text = "Link to existing activity";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(860, 520);
            MinimumSize = new Size(680, 420);

            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(8, 8, 8, 4)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.Controls.Add(Line($"{claim.ServiceDate:d}    {claim.Patient}    {claim.Provider}", bold: true));
            header.Controls.Add(Line($"Billed {claim.Billed:c2}    Patient responsibility {claim.PatientResponsibility:c2}", bold: false));
            _range.Margin = new Padding(0, 12, 0, 4);
            header.Controls.Add(_range);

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
            _grid.Columns.AddRange(TextColumn(nameof(CareActivityRow.Date), "Date", "d"), TextColumn(nameof(CareActivityRow.Person), "Person", null), TextColumn(nameof(CareActivityRow.Kind), "Type", null), TextColumn(nameof(CareActivityRow.Description), "Description", null));
            _grid.Columns[nameof(CareActivityRow.Description)]!.FillWeight = 240;
            foreach (DataGridViewColumn column in _grid.Columns)
                column.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.SelectionChanged += (_, _) => _link.Enabled = Selected() is not null;
            _grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    AcceptLink();
            };

            var buttons = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Padding = new Padding(8, 8, 8, 8)
            };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var left = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };
            _showMore.Click += (_, _) =>
            {
                _days += ExpandDays;
                Reload(keepSelection: true);
            };
            left.Controls.Add(_showMore);
            var right = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = new Padding(0)
            };
            _link.Click += (_, _) => AcceptLink();
            right.Controls.Add(_cancel);
            right.Controls.Add(_link);
            buttons.Controls.Add(left, 0, 0);
            buttons.Controls.Add(right, 1, 0);

            Controls.Add(_grid);
            Controls.Add(buttons);
            Controls.Add(header);
            AcceptButton = _link;
            CancelButton = _cancel;
            Reload(keepSelection: false);
        }

        private void Reload(bool keepSelection)
        {
            var keep = keepSelection ? Selected()?.Id : null;
            var visible = VisibleActivities().ToList();
            var hidden = _activities.Count - visible.Count;
            _grid.DataSource = visible;
            if (keep is Guid id)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (row.DataBoundItem is CareActivityRow activity && activity.Id == id && row.Cells.Count > 0)
                    {
                        _grid.CurrentCell = row.Cells[0];
                        break;
                    }
                }
            }

            _range.Text = visible.Count == 0
                ? $"No activities within {_days} days of the service date."
                : $"Activities within {_days} days of the service date.";
            _showMore.Enabled = hidden > 0;
            _showMore.Text = hidden > 0 ? $"Show more ({hidden} hidden)" : "Show more";
            _link.Enabled = Selected() is not null;
        }

        private IEnumerable<CareActivityRow> VisibleActivities() =>
            _activities
                .Where(activity => Math.Abs((activity.Date.Date - _claim.ServiceDate.Date).TotalDays) <= _days)
                .OrderBy(activity => activity.Date)
                .ThenBy(activity => activity.Person, StringComparer.OrdinalIgnoreCase);

        private CareActivityRow? Selected() => _grid.CurrentRow?.DataBoundItem as CareActivityRow;

        private void AcceptLink()
        {
            if (Selected() is not CareActivityRow activity)
                return;
            ActivityId = activity.Id;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static Label Line(string text, bool bold) => new()
        {
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4),
            Font = new Font("Segoe UI", bold ? 10F : 9F, bold ? FontStyle.Bold : FontStyle.Regular),
            Text = text
        };

        private static DataGridViewTextBoxColumn TextColumn(string property, string header, string? format) => new()
        {
            Name = property,
            DataPropertyName = property,
            HeaderText = header,
            ReadOnly = true,
            DefaultCellStyle = { Format = format ?? "" }
        };
    }
}
