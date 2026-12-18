using System.ComponentModel;
using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Categories;
using THMS.Logic.Finance.Transactions;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class SplitRowsEditor : UserControl
    {
        private readonly Guid? _fundingAccountId;
        private readonly IReadOnlyList<Account> _accounts;
        private readonly BindingList<SplitRowEdit> _rows = [];
        private readonly DataGridView _grid = new();
        private readonly DataGridViewComboBoxColumn _categoryColumn;
        private readonly Label _summary = new();
        private List<ExpenseCategory> _categories;
        private decimal _parentAmount;

        public SplitRowsEditor(
            IReadOnlyList<ExpenseCategory> categories,
            IReadOnlyList<Account> accounts,
            Guid? fundingAccountId = null)
        {
            _categories = categories.ToList();
            _accounts = accounts;
            _fundingAccountId = fundingAccountId;
            Dock = DockStyle.Fill;
            Padding = new Padding(24, 4, 24, 8);

            _summary.Dock = DockStyle.Fill;
            _summary.TextAlign = ContentAlignment.MiddleRight;

            var summaryFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            var title = new Label
            {
                Text = "Splits",
                Font = summaryFont,
                AutoSize = true,
                Dock = DockStyle.Left,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _summary.Font = summaryFont;

            var summaryBar = new Panel { Dock = DockStyle.Top, Height = 28 };
            summaryBar.Controls.Add(_summary);
            summaryBar.Controls.Add(title);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 8, 0, 0),
                WrapContents = true
            };
            var add = new ThmsButton { Text = "Add Split" };
            var remove = new ThmsButton { Text = "Remove Split", Destructive = true };
            var balance = new ThmsButton { Text = "Auto-Balance" };
            var mortgage = new ThmsButton { Text = "Mortgage Payment" };
            add.Click += (_, _) => AddRow();
            remove.Click += (_, _) => RemoveSelected();
            balance.Click += (_, _) => AutoBalance();
            mortgage.Click += (_, _) => ApplyMortgagePayment();
            buttons.Controls.Add(add);
            buttons.Controls.Add(remove);
            buttons.Controls.Add(balance);
            buttons.Controls.Add(mortgage);

            _categoryColumn = new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.CategoryId),
                HeaderText = "Category",
                DisplayMember = nameof(CategoryOption.Name),
                ValueMember = nameof(CategoryOption.Id),
                DataSource = CategoryOptions(),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FlatStyle = FlatStyle.Flat
            };
            ConfigureGrid();

            Controls.Add(_grid);
            Controls.Add(buttons);
            Controls.Add(summaryBar);
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public decimal ParentAmount
        {
            get => _parentAmount;
            set
            {
                _parentAmount = value;
                UpdateSummary();
            }
        }

        public bool HasRows => _rows.Count > 0;

        public void LoadRows(IEnumerable<SplitTransactionRow> existing)
        {
            _rows.RaiseListChangedEvents = false;
            _rows.Clear();
            var seed = existing.ToList();
            if (seed.Count == 0)
                _rows.Add(NewRow(_parentAmount, InferType(_parentAmount)));
            else
            {
                foreach (var split in seed)
                    _rows.Add(ToEdit(split));
            }

            _rows.RaiseListChangedEvents = true;
            _rows.ResetBindings();
            UpdateSummary();
        }

        public void SetCategories(IReadOnlyList<ExpenseCategory> categories)
        {
            EndEdit();
            _categories = categories.ToList();
            _categoryColumn.DataSource = CategoryOptions();
        }

        private void OnEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (_grid.CurrentCell?.OwningColumn == _categoryColumn && e.Control is ComboBox combo)
                CategoryTreeUi.ShowAmpersands(combo);
        }

        private void OnCategoryCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != _categoryColumn.Index || e.Graphics is null || e.CellStyle is null
                || e.FormattedValue is not string text || !text.Contains('&'))
                return;

            e.Paint(e.ClipBounds, DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
            var selected = (e.State & DataGridViewElementStates.Selected) != 0;
            var color = selected ? e.CellStyle.SelectionForeColor : e.CellStyle.ForeColor;
            var bounds = e.CellBounds;
            bounds.Inflate(-2, 0);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                e.CellStyle.Font,
                bounds,
                color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            e.Handled = true;
        }

        public void EndEdit() => _grid.EndEdit();

        public List<SplitTransactionRow> ToSplitRows() =>
            _rows.Select(FromEdit).ToList();

        private void ConfigureGrid()
        {
            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AutoGenerateColumns = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.DataSource = _rows;
            DataGridViewUtil.EnableDoubleBuffering(_grid);

            var amount = new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.Amount),
                HeaderText = "Amount",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells
            };
            amount.DefaultCellStyle.Format = "c2";

            var type = new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.Type),
                HeaderText = "Type",
                DataSource = Enum.GetValues<SplitType>(),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FillWeight = 120,
                FlatStyle = FlatStyle.Flat
            };

            var fromAccounts = new List<AccountOption> { new("(none)", Guid.Empty) };
            var toAccounts = new List<AccountOption> { new("(none)", Guid.Empty) };
            foreach (var account in _accounts.OrderBy(a => a.Name))
            {
                fromAccounts.Add(new AccountOption(account.Name, account.Id));
                toAccounts.Add(new AccountOption(account.Name, account.Id));
            }

            var fromAccount = new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.FromAccountId),
                HeaderText = "From Account",
                DisplayMember = nameof(AccountOption.Name),
                ValueMember = nameof(AccountOption.Id),
                DataSource = fromAccounts,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FlatStyle = FlatStyle.Flat
            };
            var toAccount = new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.ToAccountId),
                HeaderText = "To Account",
                DisplayMember = nameof(AccountOption.Name),
                ValueMember = nameof(AccountOption.Id),
                DataSource = toAccounts,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                FlatStyle = FlatStyle.Flat
            };

            var notes = new DataGridViewTextBoxColumn
            {
                DataPropertyName = nameof(SplitRowEdit.Notes),
                HeaderText = "Notes",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
            };

            _grid.Columns.AddRange(amount, _categoryColumn, type, fromAccount, toAccount, notes);
            _grid.EditingControlShowing += OnEditingControlShowing;
            _grid.CellPainting += OnCategoryCellPainting;
            _grid.DataError += (_, e) => e.ThrowException = false;
            _grid.CellValueChanged += (_, _) => UpdateSummary();
            _grid.CurrentCellDirtyStateChanged += (_, _) =>
            {
                if (!_grid.IsCurrentCellDirty)
                    return;
                if (_grid.CurrentCell is DataGridViewComboBoxCell)
                    _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _rows.ListChanged += (_, _) => UpdateSummary();
        }

        private List<CategoryOption> CategoryOptions()
        {
            var options = new List<CategoryOption> { new("(none)", Guid.Empty) };
            options.AddRange(ExpenseCategoryTree.Flatten(_categories, includeInactive: false)
                .Select(category => new CategoryOption(ExpenseCategoryTree.IndentedName(_categories, category), category.Id)));
            return options;
        }

        private void ApplyMortgagePayment()
        {
            if (!_accounts.OfType<MortgageAccount>().Any())
            {
                MessageBox.Show(this, "Add a mortgage account first.", "Mortgage Payment",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            EndEdit();
            using var dialog = new MortgagePaymentDialog(
                _parentAmount,
                _accounts,
                ToSplitRows(),
                _fundingAccountId);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;

            _rows.Clear();
            foreach (var split in dialog.Splits)
                _rows.Add(ToEdit(split));
            UpdateSummary();
        }

        private void AddRow() =>
            _rows.Add(NewRow(SplitTransactionMath.Remaining(_parentAmount, _rows.Select(FromEdit)), InferType(_parentAmount)));

        private void RemoveSelected()
        {
            if (_grid.CurrentRow?.DataBoundItem is not SplitRowEdit row)
                return;
            _rows.Remove(row);
            if (_rows.Count == 0)
                AddRow();
        }

        private void AutoBalance()
        {
            if (_rows.Count == 0)
                AddRow();

            var target = _grid.CurrentRow?.DataBoundItem as SplitRowEdit ?? _rows[^1];
            var others = _rows.Where(row => row != target).Select(FromEdit);
            target.Amount = SplitTransactionMath.Remaining(_parentAmount, others);
            _rows.ResetItem(_rows.IndexOf(target));
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            var sum = _rows.Sum(row => row.Amount);
            var remaining = _parentAmount - sum;
            _summary.Text = $"Sum {sum:c2}  •  Remaining {remaining:c2}";
            _summary.ForeColor = SplitTransactionMath.AmountsMatch(_parentAmount, _rows.Select(FromEdit))
                ? SystemColors.ControlText
                : Color.Firebrick;
        }

        private static SplitType InferType(decimal amount) =>
            amount >= 0 ? SplitType.Income : SplitType.Expense;

        private static SplitRowEdit NewRow(decimal amount, SplitType type) =>
            new()
            {
                Id = Guid.NewGuid(),
                Amount = amount,
                Type = type
            };

        private static SplitRowEdit ToEdit(SplitTransactionRow split) =>
            new()
            {
                Id = split.Id == Guid.Empty ? Guid.NewGuid() : split.Id,
                Amount = split.Amount,
                CategoryId = split.CategoryId ?? Guid.Empty,
                Type = split.Type,
                FromAccountId = split.FromAccountId ?? Guid.Empty,
                ToAccountId = split.ToAccountId ?? split.TransferAccountId ?? Guid.Empty,
                Notes = split.Notes ?? ""
            };

        private SplitTransactionRow FromEdit(SplitRowEdit row)
        {
            var category = _categories.FirstOrDefault(item => item.Id == row.CategoryId);
            return new SplitTransactionRow
            {
                Id = row.Id == Guid.Empty ? Guid.NewGuid() : row.Id,
                Amount = row.Amount,
                CategoryId = row.CategoryId == Guid.Empty ? null : row.CategoryId,
                Category = category?.Name,
                Type = row.Type,
                FromAccountId = row.FromAccountId == Guid.Empty ? null : row.FromAccountId,
                ToAccountId = row.ToAccountId == Guid.Empty ? null : row.ToAccountId,
                TransferAccountId = row.ToAccountId == Guid.Empty ? null : row.ToAccountId,
                Notes = string.IsNullOrWhiteSpace(row.Notes) ? null : row.Notes.Trim()
            };
        }

        private sealed class SplitRowEdit
        {
            public Guid Id { get; set; }
            public decimal Amount { get; set; }
            public Guid CategoryId { get; set; }
            public SplitType Type { get; set; }
            public Guid FromAccountId { get; set; }
            public Guid ToAccountId { get; set; }
            public string Notes { get; set; } = "";
        }

        private sealed record CategoryOption(string Name, Guid Id);
        private sealed record AccountOption(string Name, Guid Id);
    }
}
