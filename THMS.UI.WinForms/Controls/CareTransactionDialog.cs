using THMS.Domain.Finance.Accounts;

namespace THMS.UI.WinForms.Controls
{
    internal delegate IReadOnlyList<CareTransactionChoice> CareTransactionSearch(
        DateTime from,
        DateTime through,
        Guid? accountId);

    internal delegate IReadOnlyList<CarePaymentAuditRow> CareActivityAudit(DateTime from, DateTime through);

    internal sealed class CarePaymentAuditRow
    {
        public string Activities { get; init; } = "";
        public DateTime? Date { get; init; }
        public string Account { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Charge { get; init; }
        public decimal Applied { get; init; }
    }

    internal sealed class CareTransactionChoice
    {
        public Guid TransactionId { get; init; }
        public Guid AccountId { get; init; }
        public DateTime Date { get; init; }
        public string Account { get; init; } = "";
        public string Description { get; init; } = "";
        public decimal Amount { get; init; }
        public decimal AlreadyApplied { get; init; }
    }

    internal sealed class CareTransactionDialog : Form
    {
        private readonly DataGridView _grid = new()
        {
            Name = "Transactions",
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill
        };
        private readonly ThmsTextBox _search = new() { PlaceholderText = "Search", Dock = DockStyle.Fill };
        private readonly NumericUpDown? _amount;
        private readonly DateTimePicker _from = new() { Name = "From", Format = DateTimePickerFormat.Short };
        private readonly DateTimePicker _through = new() { Name = "Through", Format = DateTimePickerFormat.Short };
        private readonly ComboBox _account = new() { Name = "Account", DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly List<Guid?> _accountIds = [];
        private readonly CareTransactionSearch? _searcher;
        private readonly CareActivityAudit? _audit;
        private readonly bool _canLink;
        private readonly Panel? _auditPanel;
        private readonly Label? _auditLabel;
        private readonly DataGridView? _auditGrid;
        private ThmsButton? _link;
        private ThmsButton? _create;
        private Label? _left;
        private List<CareTransactionChoice> _choices;

        public CareTransactionDialog(
            IReadOnlyList<CareTransactionChoice> choices,
            bool captureAmount,
            string title,
            bool canLink = true)
            : this(choices, captureAmount, title, canLink, search: null, accounts: null, from: DateTime.Today, through: DateTime.Today)
        {
        }

        public CareTransactionDialog(
            CareTransactionSearch search,
            DateTime from,
            DateTime through,
            IReadOnlyList<Account> accounts,
            bool canLink,
            CareActivityAudit? audit = null,
            Guid? selectedAccountId = null,
            bool captureAmount = true,
            string? title = null)
            : this(
                [],
                captureAmount,
                title ?? (captureAmount ? "Payment" : "Reconcile Reimbursement"),
                canLink,
                search,
                accounts,
                from,
                through,
                audit,
                selectedAccountId)
        {
        }

        private CareTransactionDialog(
            IReadOnlyList<CareTransactionChoice> choices,
            bool captureAmount,
            string title,
            bool canLink,
            CareTransactionSearch? search,
            IReadOnlyList<Account>? accounts,
            DateTime from,
            DateTime through,
            CareActivityAudit? audit = null,
            Guid? selectedAccountId = null)
        {
            _searcher = search;
            _audit = audit;
            _canLink = canLink;
            _choices = choices.OrderByDescending(choice => choice.Date).ToList();
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(980, 560);
            MinimumSize = new Size(780, 440);
            DataGridViewUtil.EnableDoubleBuffering(_grid);

            _grid.Columns.AddRange(
                DateColumn(nameof(CareTransactionChoice.Date), "Date"),
                TextColumn(nameof(CareTransactionChoice.Account), "Account"),
                TextColumn(nameof(CareTransactionChoice.Description), "Description"),
                MoneyColumn(nameof(CareTransactionChoice.Amount), "Amount"));
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.Columns[nameof(CareTransactionChoice.Account)]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            var description = _grid.Columns[nameof(CareTransactionChoice.Description)]!;
            description.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            description.FillWeight = 300;
            description.MinimumWidth = 180;
            _search.TextChanged += (_, _) => ApplyFilter();
            ApplyFilter();

            Control? filters = null;
            if (_searcher is not null)
            {
                _from.Value = from.Date;
                _through.Value = through.Date;
                _accountIds.Add(null);
                _account.Items.Add("Any account");
                foreach (var account in (accounts ?? []).OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase))
                {
                    _accountIds.Add(account.Id);
                    _account.Items.Add(string.IsNullOrWhiteSpace(account.Name) ? "Account" : account.Name);
                }

                _account.SelectedIndex = 0;
                if (selectedAccountId is Guid id)
                {
                    var index = _accountIds.FindIndex(item => item == id);
                    if (index >= 0)
                        _account.SelectedIndex = index;
                }

                var find = new ThmsButton { Text = "Find", Name = "Find" };
                find.Click += (_, _) => Find();
                filters = FilterBar(find);
            }

            var searchLabel = new Label
            {
                Name = "SearchLabel",
                Text = "Search",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 8, 4),
                UseMnemonic = false
            };
            var searchRow = new TableLayoutPanel
            {
                Name = "SearchRow",
                Dock = DockStyle.Top,
                ColumnCount = 2,
                Padding = new Padding(8, 8, 8, 4)
            };
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchRow.Controls.Add(searchLabel, 0, 0);
            _search.Margin = new Padding(0, 4, 0, 4);
            searchRow.Controls.Add(_search, 1, 0);

            Control? amountRow = null;
            if (captureAmount)
            {
                _amount = CareUncoveredDialog.MoneyInput("Amount", signed: true);
                _grid.SelectionChanged += (_, _) => PrefillAmount();
                var row = new FlowLayoutPanel
                {
                    Dock = DockStyle.Bottom,
                    WrapContents = false,
                    Padding = new Padding(8, 4, 8, 4),
                    Height = 40
                };
                row.Controls.Add(new Label { Text = "Amount to apply", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 8, 0) });
                _amount.Width = 140;
                row.Controls.Add(_amount);
                _left = new Label
                {
                    Name = "LeftToApply",
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    Margin = new Padding(12, 8, 0, 0),
                    UseMnemonic = false
                };
                row.Controls.Add(_left);
                row.Height = Math.Max(48, _amount.PreferredSize.Height + row.Padding.Vertical + 8);
                amountRow = row;
            }

            if (_audit is not null)
            {
                _auditLabel = new Label
                {
                    Name = "ActivityCheck",
                    Dock = DockStyle.Top,
                    Height = 32,
                    Padding = new Padding(8, 8, 8, 0),
                    UseMnemonic = false
                };
                _auditGrid = new DataGridView
                {
                    Name = "OverApplied",
                    ReadOnly = true,
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AutoGenerateColumns = false,
                    RowHeadersVisible = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    MultiSelect = false,
                    BackgroundColor = Color.White,
                    BorderStyle = BorderStyle.None,
                    Dock = DockStyle.Fill,
                    Visible = false
                };
                DataGridViewUtil.EnableDoubleBuffering(_auditGrid);
                _auditGrid.Columns.AddRange(
                    TextColumn(nameof(CarePaymentAuditRow.Activities), "Activities"),
                    DateColumn(nameof(CarePaymentAuditRow.Date), "Date"),
                    TextColumn(nameof(CarePaymentAuditRow.Account), "Account"),
                    TextColumn(nameof(CarePaymentAuditRow.Description), "Description"),
                    MoneyColumn(nameof(CarePaymentAuditRow.Charge), "Charge"),
                    MoneyColumn(nameof(CarePaymentAuditRow.Applied), "Applied"));
                _auditGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
                _auditGrid.Columns[nameof(CarePaymentAuditRow.Activities)]!.FillWeight = 220;
                _auditGrid.Columns[nameof(CarePaymentAuditRow.Description)]!.FillWeight = 180;
                _auditPanel = new Panel { Name = "ActivityAudit", Dock = DockStyle.Bottom, Height = 40 };
                _auditPanel.Controls.Add(_auditGrid);
                _auditPanel.Controls.Add(_auditLabel);
            }

            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            _link = new ThmsButton
            {
                Text = captureAmount ? "Link to activity" : "Reconcile",
                Name = "Save",
                Enabled = !captureAmount || canLink
            };
            _link.Click += (_, _) => OnSave(createActivity: false);
            var save = _link;
            if (captureAmount)
            {
                _create = new ThmsButton { Text = "Create activity", Name = "CreateActivity" };
                _create.Click += (_, _) => OnSave(createActivity: true);
            }

            ThmsButton? create = _create;

            AcceptButton = captureAmount && !canLink ? create : save;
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
            if (create is not null)
                buttons.Controls.Add(create);

            var host = new Panel { Dock = DockStyle.Fill };
            host.Controls.Add(_grid);
            if (_auditPanel is not null)
                host.Controls.Add(_auditPanel);
            if (amountRow is not null)
                host.Controls.Add(amountRow);
            host.Controls.Add(searchRow);
            if (filters is not null)
                host.Controls.Add(filters);
            Controls.Add(host);
            Controls.Add(buttons);
            PrefillAmount();
            FitChrome(searchRow, filters as TableLayoutPanel);
            Load += (_, _) =>
            {
                FitChrome(searchRow, filters as TableLayoutPanel);
                PrefillAmount();
            };
            FontChanged += (_, _) => FitChrome(searchRow, filters as TableLayoutPanel);
            if (_searcher is not null)
                Find();
        }

        private void FitChrome(TableLayoutPanel searchRow, TableLayoutPanel? filters)
        {
            var searchLabel = searchRow.Controls.OfType<Label>().First();
            var textWidth = TextRenderer.MeasureText(
                searchLabel.Text,
                searchLabel.Font,
                Size.Empty,
                TextFormatFlags.SingleLine).Width + 12;
            searchLabel.AutoSize = false;
            searchLabel.AutoEllipsis = false;
            searchLabel.Size = new Size(textWidth, searchLabel.Font.Height + 4);
            searchRow.ColumnStyles[0].Width = textWidth + searchLabel.Margin.Horizontal;
            var searchHeight = Math.Max(_search.PreferredSize.Height, searchLabel.PreferredSize.Height);
            searchRow.Height = searchHeight + searchRow.Padding.Vertical + 12;

            if (filters is null)
                return;
            var dateWidth = TextRenderer.MeasureText(
                "12/30/2026",
                Font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 44;
            filters.ColumnStyles[1].Width = dateWidth;
            filters.ColumnStyles[3].Width = dateWidth;
            var find = filters.Controls.OfType<Button>().FirstOrDefault();
            if (find is not null)
                filters.ColumnStyles[5].Width = find.PreferredSize.Width + 16;
            var filterHeight = new[] { _from.PreferredSize.Height, _through.PreferredSize.Height, _account.PreferredSize.Height, find?.PreferredSize.Height ?? 0 }.Max();
            filters.Height = filterHeight + filters.Padding.Vertical + 12;
        }

        private Control FilterBar(Control find)
        {
            var bar = new TableLayoutPanel
            {
                Name = "PaymentFilters",
                Dock = DockStyle.Top,
                ColumnCount = 6,
                Height = 44,
                Padding = new Padding(8, 8, 8, 0)
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            bar.Controls.Add(FieldLabel("From"), 0, 0);
            CenterInRow(_from, stretchWidth: true);
            bar.Controls.Add(_from, 1, 0);
            bar.Controls.Add(FieldLabel("Through"), 2, 0);
            CenterInRow(_through, stretchWidth: true);
            bar.Controls.Add(_through, 3, 0);
            CenterInRow(_account, stretchWidth: true);
            bar.Controls.Add(_account, 4, 0);
            CenterInRow(find, stretchWidth: false);
            find.Margin = new Padding(8, 0, 0, 0);
            bar.Controls.Add(find, 5, 0);
            return bar;
        }

        private static void CenterInRow(Control control, bool stretchWidth)
        {
            control.Dock = DockStyle.None;
            control.Anchor = stretchWidth ? AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Left;
            control.Margin = new Padding(0, 0, 8, 0);
        }

        private static Label FieldLabel(string text) => new()
        {
            Text = text,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 8, 0),
            UseMnemonic = false
        };

        private void Find()
        {
            if (_searcher is null)
                return;
            var from = _from.Value.Date;
            var through = _through.Value.Date;
            if (through < from)
                (from, through) = (through, from);
            Guid? accountId = _account.SelectedIndex >= 0 && _account.SelectedIndex < _accountIds.Count
                ? _accountIds[_account.SelectedIndex]
                : null;
            _choices = _searcher(from, through, accountId)
                .OrderByDescending(choice => choice.Date)
                .ToList();
            ApplyFilter();
            ShowAudit(from, through);
        }

        public Guid TransactionId { get; private set; }
        public DateTime TransactionDate { get; private set; }
        public string TransactionDescription { get; private set; } = "";
        public decimal TransactionAmount { get; private set; }
        public bool CreateActivity { get; private set; }
        public decimal Amount => _amount?.Value ?? 0;

        private void OnSave(bool createActivity)
        {
            if (_grid.CurrentRow?.DataBoundItem is not CareTransactionChoice choice)
            {
                MessageBox.Show(this, "Choose a transaction.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (_amount is { Enabled: false })
            {
                MessageBox.Show(this, "Nothing left to apply. Other activities already use this charge.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            TransactionId = choice.TransactionId;
            TransactionDate = choice.Date;
            TransactionDescription = choice.Description;
            TransactionAmount = choice.Amount;
            CreateActivity = createActivity;
            DialogResult = DialogResult.OK;
        }

        private void ShowAudit(DateTime from, DateTime through)
        {
            if (_audit is null || _auditLabel is null || _auditGrid is null || _auditPanel is null)
                return;
            var rows = _audit(from, through).ToList();
            _auditGrid.DataSource = rows;
            var problems = rows.Count > 0;
            _auditGrid.Visible = problems;
            _auditLabel.Text = problems
                ? "Activities in this range have payments that add up to more than the charge."
                : "Activities in this range: payment totals are within their charges.";
            _auditPanel.Height = problems ? _auditLabel.Height + 120 : _auditLabel.Height + 8;
        }

        private void PrefillAmount()
        {
            if (_amount is null)
                return;
            if (_grid.CurrentRow?.DataBoundItem is not CareTransactionChoice choice)
            {
                _amount.Enabled = false;
                if (_left is not null)
                    _left.Text = "";
                SetLinkEnabled(false);
                return;
            }

            var room = CareAmountLimit.Apply(
                _amount,
                choice.Amount,
                choice.AlreadyApplied,
                choice.Amount - choice.AlreadyApplied,
                out var note);
            if (_left is not null)
                _left.Text = note;
            SetLinkEnabled(room);
        }

        private void SetLinkEnabled(bool room)
        {
            if (_link is not null && _amount is not null)
                _link.Enabled = _canLink && room;
            if (_create is not null)
                _create.Enabled = room;
        }

        private void ApplyFilter()
        {
            var search = _search.Text.Trim();
            var rows = search.Length == 0
                ? _choices
                : _choices.Where(choice =>
                    choice.Description.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || choice.Account.Contains(search, StringComparison.OrdinalIgnoreCase)
                    || choice.Amount.ToString("c2").Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
            _grid.DataSource = rows;
        }

        private static DataGridViewTextBoxColumn TextColumn(string property, string header) => new()
        {
            DataPropertyName = property,
            HeaderText = header,
            Name = property,
            ReadOnly = true
        };

        private static DataGridViewTextBoxColumn DateColumn(string property, string header)
        {
            var column = TextColumn(property, header);
            column.DefaultCellStyle.Format = "d";
            return column;
        }

        private static DataGridViewTextBoxColumn MoneyColumn(string property, string header)
        {
            var column = TextColumn(property, header);
            column.DefaultCellStyle.Format = "c2";
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            return column;
        }
    }
}
