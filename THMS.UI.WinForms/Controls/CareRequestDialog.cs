using System.Text;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.HealthCare;
using THMS.Logic.HealthCare;

namespace THMS.UI.WinForms.Controls
{
    internal readonly record struct CareRequestSubject(DateTime Date, string Person, string Description);

    internal sealed class CareRequestDialog : Form
    {
        private readonly ComboBox _account = new() { Name = "Account", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly ComboBox _source = new() { Name = "Source", DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly LinkLabel _sourceLink = new()
        {
            Name = "SourceLink",
            AutoSize = true,
            UseMnemonic = false,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 4, 0, 8)
        };
        private readonly DateTimePicker _requested = new() { Name = "RequestedOn", Format = DateTimePickerFormat.Short };
        private readonly NumericUpDown _amount;
        private readonly IReadOnlyList<Account> _accounts;
        private readonly IReadOnlyList<CareSite> _sources;
        private readonly Label? _description;
        private readonly TableLayoutPanel _stack;
        private readonly IReadOnlyList<CareRequestCandidate> _candidates;
        private readonly DataGridView? _coverage;
        private readonly bool _coversSelection;
        private string _sourceUrl = "";
        private bool _fitting;

        public CareRequestDialog(
            IReadOnlyList<Account> accounts,
            decimal ready,
            IReadOnlyList<CareSite>? sources = null,
            CareRequestSubject? subject = null,
            IReadOnlyList<CareRequestCandidate>? candidates = null)
        {
            _accounts = accounts;
            _sources = (sources ?? [])
                .OrderBy(site => site.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _requested.Value = DateTime.Today;
            _candidates = candidates ?? [];
            _amount = CareUncoveredDialog.MoneyInput("Amount");
            var ceiling = CareRequestSplit.Ceiling(Slices(), ready);
            _amount.Maximum = ceiling;
            _amount.Value = Math.Min(ceiling, Math.Max(_amount.Minimum, ready));
            _coversSelection = _candidates.Count > 1 && _amount.Value == ceiling;
            Text = "Request reimbursement";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(760, _candidates.Count > 1 ? 640 : 460);

            foreach (var account in accounts.OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase))
                _account.Items.Add(account.Name ?? "");
            if (_account.Items.Count > 0)
                _account.SelectedIndex = 0;
            foreach (var site in _sources)
                _source.Items.Add(site.Name);
            _sourceLink.LinkClicked += (_, _) => CareLinks.Open(SelectedSource()?.Url);
            if (_source.Items.Count > 0)
                _source.SelectedIndex = 0;

            _stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(16)
            };
            _stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColumnWidth()));
            _stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            if (subject is CareRequestSubject activity)
            {
                Add(_stack, "Date", Value("ActivityDate", activity.Date.ToString("d")));
                Add(_stack, "Person", Value("ActivityPerson", activity.Person));
                _description = Value("ActivityDescription", activity.Description);
                Add(_stack, "Description", _description);
            }

            Add(_stack, "Target Account", _account);
            Add(_stack, "Source", _source);
            Add(_stack, "", _sourceLink);
            Add(_stack, "Requested", _requested);
            Add(_stack, "Amount", _amount);
            _coverage = null;
            if (_candidates.Count > 1)
            {
                var note = new Label
                {
                    Name = "CoverageNote",
                    Text = _coversSelection
                        ? "The total is the sum of the selected activities, applied in the order shown."
                        : "The amount is kept. It is applied to this activity first, then to the other activities that are ready.",
                    AutoSize = true,
                    MaximumSize = new Size(700, 0),
                    UseMnemonic = false,
                    Margin = new Padding(0, 8, 0, 4)
                };
                AddSpan(note);
                _coverage = CoverageGrid();
                AddSpan(_coverage);
                _amount.ValueChanged += (_, _) => ShowCoverage();
                ShowCoverage();
            }

            _sourceLink.Dock = DockStyle.Top;
            _sourceLink.AutoSize = false;
            if (_description is not null)
                _description.Dock = DockStyle.None;
            _source.SelectedIndexChanged += (_, _) => ShowSourceLink();
            ShowSourceLink();
            Load += (_, _) => LayoutFields(lockSize: true);
            FontChanged += (_, _) => LayoutFields(lockSize: false);
            Resize += (_, _) => LayoutFields(lockSize: false);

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
            Controls.Add(_stack);
            Controls.Add(buttons);
        }

        public Guid AccountId { get; private set; }
        public DateTime RequestedOn => _requested.Value.Date;
        public decimal Amount => _amount.Value;

        public IReadOnlyList<(Guid ActivityId, decimal Amount)> Covered() =>
            CareRequestSplit.Apply(Slices(), _amount.Value);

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

        private CareSite? SelectedSource() =>
            _source.SelectedIndex >= 0 && _source.SelectedIndex < _sources.Count ? _sources[_source.SelectedIndex] : null;

        private void ShowSourceLink()
        {
            _sourceUrl = SelectedSource()?.Url?.Trim() ?? "";
            LayoutFields(lockSize: false);
        }

        private void LayoutFields(bool lockSize)
        {
            if (_fitting || IsDisposed)
                return;
            _fitting = true;
            try
            {
                _stack.ColumnStyles[0].Width = LabelColumnWidth();
                var width = Math.Max(160, ValueColumnWidth());
                if (_description is not null)
                    _description.MaximumSize = new Size(width, 0);
                var display = BreakUrl(_sourceUrl);
                if (_sourceLink.Text != display)
                    _sourceLink.Text = display;
                _sourceLink.Links.Clear();
                if (display.Length > 0)
                    _sourceLink.Links.Add(0, display.Length);
                var measured = TextRenderer.MeasureText(
                    display.Length == 0 ? " " : display,
                    _sourceLink.Font,
                    new Size(width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                _sourceLink.Height = Math.Max(measured.Height + 8, LineHeight() * 2);
                if (lockSize)
                    MinimumSize = SizeFromClientSize(ClientSize);
            }
            finally
            {
                _fitting = false;
            }
        }

        private int ValueColumnWidth()
        {
            var widths = _stack.GetColumnWidths();
            if (widths.Length > 1 && widths[1] > 40)
                return widths[1] - _sourceLink.Margin.Horizontal;
            return Math.Max(160, ClientSize.Width - LabelColumnWidth() - 48);
        }

        private int LineHeight() => TextRenderer.MeasureText("Ag", _sourceLink.Font).Height;

        private static string BreakUrl(string url)
        {
            if (url.Length == 0)
                return "";
            var builder = new StringBuilder(url.Length * 2);
            foreach (var ch in url)
            {
                builder.Append(ch);
                if (ch is '/' or '.' or '?' or '&' or '=' or '-' or '_')
                    builder.Append('\u200b');
            }

            return builder.ToString();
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

        private List<CareRequestSlice> Slices() =>
            _candidates.Select(item => new CareRequestSlice(item.ActivityId, item.Ready)).ToList();

        private void ShowCoverage()
        {
            if (_coverage is null)
                return;
            var shares = Covered().ToDictionary(share => share.ActivityId, share => share.Amount);
            var rows = _candidates
                .Where(item => shares.ContainsKey(item.ActivityId))
                .Select(item => new CoverageRow
                {
                    Date = item.Date,
                    Person = item.Person,
                    Description = item.Description,
                    Amount = shares[item.ActivityId]
                })
                .ToList();
            _coverage.DataSource = rows;
        }

        private static DataGridView CoverageGrid()
        {
            var grid = new DataGridView
            {
                Name = "CoveredActivities",
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Height = 140,
                MinimumSize = new Size(0, 140),
                ScrollBars = ScrollBars.Vertical
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(CoverageRow.Date),
                HeaderText = "Date",
                DefaultCellStyle = { Format = "d" },
                FillWeight = 70
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(CoverageRow.Person),
                HeaderText = "Person",
                FillWeight = 80
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(CoverageRow.Description),
                HeaderText = "Description",
                FillWeight = 160
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(CoverageRow.Amount),
                HeaderText = "Amount",
                DefaultCellStyle = { Format = "c2", Alignment = DataGridViewContentAlignment.MiddleRight },
                FillWeight = 70
            });
            return grid;
        }

        private void AddSpan(Control editor)
        {
            var row = _stack.RowCount;
            _stack.RowCount++;
            _stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            editor.Dock = DockStyle.Top;
            editor.Margin = new Padding(0, 4, 0, 4);
            _stack.Controls.Add(editor, 0, row);
            _stack.SetColumnSpan(editor, 2);
        }

        private static Label Value(string name, string text) => new()
        {
            Name = name,
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding(0, 8, 0, 4)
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
                Margin = new Padding(0, 8, 12, 4),
                UseMnemonic = false
            }, 0, row);
            stack.Controls.Add(editor, 1, row);
        }

        private sealed class CoverageRow
        {
            public DateTime Date { get; init; }
            public string Person { get; init; } = "";
            public string Description { get; init; } = "";
            public decimal Amount { get; init; }
        }
    }

    internal sealed class CareRequestCandidate
    {
        public Guid ActivityId { get; init; }
        public DateTime Date { get; init; }
        public string Person { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Ready { get; init; }
    }
}
