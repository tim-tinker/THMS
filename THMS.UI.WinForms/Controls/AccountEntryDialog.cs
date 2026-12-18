using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Categories;
using THMS.Logic.Finance.Transactions;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class AccountEntryDialog : Form
    {
        private readonly NumericUpDown _amount = new();
        private readonly DateTimePicker _date = new();
        private readonly ThmsTextBox _description = new();
        private readonly ComboBox _category = new();
        private readonly ComboBox? _sleeve;
        private readonly Label? _sleeveLabel;
        private readonly SplitRowsEditor _splits;
        private readonly TableLayoutPanel _layout = new();
        private readonly Panel _header = new();
        private readonly Panel _footer = new();
        private readonly Button _save = new ThmsButton { Text = "Save", TabIndex = 5 };
        private readonly Button _cancel = new ThmsButton { Text = "Cancel", TabIndex = 6 };
        private readonly bool _chooseMortgageSleeve;
        private readonly bool _requireCategory;
        private readonly bool _lockCategory;
        private readonly bool _lockAmount;
        private readonly Guid? _lockedCategoryValue;
        private readonly List<SplitTransactionRow> _existingSplits;
        private readonly int _headerHeightWithSleeve;
        private readonly int _headerHeightWithoutSleeve;
        private Size _compactClientSize;
        private List<ExpenseCategory> _categories;
        private List<SplitTransactionRow> _pendingSplits = [];
        private Guid? _categoryId;
        private bool _displaySplit;
        private bool _loadingCategories;

        private static readonly Font DescriptionFont = new("Segoe UI", 14F, FontStyle.Bold);
        private static readonly Font AmountFont = new("Segoe UI", 16F, FontStyle.Bold);
        private static readonly Font LabelFont = new("Segoe UI", 9F, FontStyle.Bold);
        private static readonly Font HintFont = new("Segoe UI", 9F);

        public decimal Amount { get; private set; }
        public DateTime Date { get; private set; }
        public string Description { get; private set; } = "";
        public Guid? CategoryId { get; private set; }
        public MortgageSleeve MortgageSleeve { get; private set; }
        public bool HasPendingSplits { get; private set; }
        public IReadOnlyList<SplitTransactionRow> PendingSplits => _pendingSplits;

        public AccountEntryDialog(
            string hint,
            IReadOnlyList<ExpenseCategory> categories,
            Guid? lockedCategoryId = null,
            string? defaultDescription = null,
            decimal? initialAmount = null,
            DateTime? initialDate = null,
            Guid? initialCategoryId = null,
            bool lockAmount = false,
            bool lockCategory = false,
            bool categoryIsSplit = false,
            IReadOnlyList<Account>? accounts = null,
            IEnumerable<SplitTransactionRow>? existingSplits = null,
            bool chooseMortgageSleeve = false,
            MortgageSleeve mortgageSleeve = MortgageSleeve.None,
            Guid? fundingAccountId = null,
            IReadOnlyList<TransactionDetailLine>? details = null)
        {
            Text = details?.FirstOrDefault(line => line.Label == "Type")?.Value ?? "Transaction Details";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;

            var accountList = accounts ?? [];
            _categories = categories.ToList();
            _existingSplits = existingSplits?.Select(split => split.Clone()).ToList() ?? [];
            _chooseMortgageSleeve = chooseMortgageSleeve;
            if (chooseMortgageSleeve)
            {
                _sleeve = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
                _sleeve.Items.AddRange(["Loan", "Escrow"]);
                _sleeve.SelectedIndex = mortgageSleeve == MortgageSleeve.Escrow ? 1 : 0;
            }
            _categoryId = lockedCategoryId ?? initialCategoryId;
            _displaySplit = categoryIsSplit;
            _lockCategory = lockCategory || lockedCategoryId is not null;
            _lockAmount = lockAmount;
            _requireCategory = lockedCategoryId is not null;
            _lockedCategoryValue = lockedCategoryId ?? (lockCategory ? initialCategoryId : null);
            _splits = new SplitRowsEditor(_categories, accountList, fundingAccountId)
            {
                Visible = false
            };

            const int margin = 24;
            const int contentWidth = 680;
            const int fieldGap = 18;
            const int labelGap = 4;
            var y = margin;

            _description.Font = DescriptionFont;
            _description.Left = margin;
            _description.Top = y;
            _description.Width = contentWidth;
            _description.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _description.TabIndex = 0;
            _description.Text = defaultDescription ?? "";
            _header.Controls.Add(_description);
            y += _description.Height + fieldGap;

            _amount.Font = AmountFont;
            _amount.TextAlign = HorizontalAlignment.Right;
            _amount.DecimalPlaces = 2;
            _amount.ThousandsSeparator = true;
            _amount.Minimum = -1_000_000;
            _amount.Maximum = 1_000_000;
            _amount.Width = 200;
            _amount.Left = margin;
            _amount.TabIndex = 1;
            _amount.Enabled = !lockAmount;
            if (initialAmount is decimal amount)
                _amount.Value = Math.Clamp(amount, _amount.Minimum, _amount.Maximum);

            var hintWidth = contentWidth - _amount.Width - 16;
            Label? hintLabel = null;
            if (!string.IsNullOrWhiteSpace(hint))
            {
                hintLabel = new Label
                {
                    Text = hint,
                    Font = HintFont,
                    ForeColor = Color.FromArgb(70, 70, 70),
                    AutoSize = true,
                    MaximumSize = new Size(hintWidth, 0)
                };
                _header.Controls.Add(hintLabel);
            }

            var rowHeight = Math.Max(_amount.Height, hintLabel?.Height ?? 0);
            _amount.Top = y + Math.Max(0, (rowHeight - _amount.Height) / 2);
            if (hintLabel is not null)
            {
                hintLabel.Left = _amount.Right + 16;
                hintLabel.Top = y + Math.Max(0, (rowHeight - hintLabel.Height) / 2);
            }

            _header.Controls.Add(_amount);
            y += rowHeight + fieldGap;

            var dateLabel = FieldLabel("Date");
            dateLabel.Left = margin;
            dateLabel.Top = y;
            _header.Controls.Add(dateLabel);
            y += dateLabel.Height + labelGap;

            _date.Left = margin;
            _date.Top = y;
            _date.Width = _amount.Width;
            _date.Format = DateTimePickerFormat.Short;
            _date.TabIndex = 2;
            _date.Value = initialDate is DateTime date && date.Year > 1 ? date.Date : DateTime.Today;
            _header.Controls.Add(_date);
            y += _date.Height + fieldGap;

            var categoryLabel = FieldLabel("Category");
            categoryLabel.Left = margin;
            categoryLabel.Top = y;
            _header.Controls.Add(categoryLabel);
            y += categoryLabel.Height + labelGap;

            _category.Left = margin;
            _category.Top = y;
            _category.Width = contentWidth;
            _category.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _category.DropDownStyle = ComboBoxStyle.DropDownList;
            _category.TabIndex = 3;
            _category.SelectionChangeCommitted += OnCategoryCommitted;
            _category.Enabled = !_lockCategory;
            _header.Controls.Add(_category);
            BindCategories();
            y += _category.Height + fieldGap;
            if (details is { Count: > 0 })
                y = AddDetails(details, y, margin, contentWidth);
            _headerHeightWithoutSleeve = y;

            if (_sleeve is not null)
            {
                _sleeveLabel = FieldLabel("Applies to");
                _sleeveLabel.Left = margin;
                _sleeveLabel.Top = y;
                _header.Controls.Add(_sleeveLabel);
                y += _sleeveLabel.Height + labelGap;
                _sleeve.Left = margin;
                _sleeve.Top = y;
                _sleeve.TabIndex = 4;
                _header.Controls.Add(_sleeve);
                y += _sleeve.Height + fieldGap;
            }

            _headerHeightWithSleeve = y;
            _header.Height = _sleeve is not null && !_displaySplit
                ? _headerHeightWithSleeve
                : _headerHeightWithoutSleeve;
            _header.Dock = DockStyle.Fill;
            if (_sleeve is not null)
            {
                _sleeve.Visible = !_displaySplit;
                _sleeveLabel!.Visible = !_displaySplit;
            }

            _save.Click += OnSave;
            _cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            _footer.Controls.Add(_save);
            _footer.Controls.Add(_cancel);
            _footer.Height = 12 + Math.Max(_save.PreferredSize.Height, _cancel.PreferredSize.Height) + 16;
            _footer.Dock = DockStyle.Fill;
            _footer.Resize += (_, _) => PlaceButtons();

            _layout.Dock = DockStyle.Fill;
            _layout.ColumnCount = 1;
            _layout.RowCount = 3;
            _layout.GrowStyle = TableLayoutPanelGrowStyle.FixedSize;
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, _header.Height));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, _footer.Height));
            _layout.Controls.Add(_header, 0, 0);
            _layout.Controls.Add(_splits, 0, 1);
            _layout.Controls.Add(_footer, 0, 2);
            Controls.Add(_layout);

            _compactClientSize = new Size(margin + contentWidth + margin, _headerHeightWithSleeve + _footer.Height);
            ClientSize = _compactClientSize;
            PlaceButtons();
            AcceptButton = _save;
            CancelButton = _cancel;
            ActiveControl = _description;
            _amount.ValueChanged += (_, _) => _splits.ParentAmount = _amount.Value;

            if (_displaySplit)
                ShowSplits();
        }

        public void ApplyTo(
            AccountActivityOrchestrator activity,
            TransactionOrchestrator transactions,
            BaseTransaction parent,
            decimal ledgerAmount,
            MortgageSleeve? sleeve)
        {
            List<SplitTransactionRow> rows = [];
            if (HasPendingSplits)
            {
                rows = PendingSplits.Select(split => split.Clone()).ToList();
                SplitTransactionValidator.Validate(ledgerAmount, rows);
            }

            var removedSplits = parent.HasSplits && !HasPendingSplits
                ? parent.Splits.Select(split => split.Clone()).ToList()
                : null;
            if (removedSplits is not null)
                transactions.ClearSplits(parent.Id);

            try
            {
                activity.UpdateLedgerEntry(
                    parent.Id,
                    Date,
                    ledgerAmount,
                    Description,
                    HasPendingSplits ? parent.CategoryId : CategoryId,
                    sleeve,
                    preserveSplits: HasPendingSplits);
            }
            catch
            {
                if (removedSplits is { Count: > 0 })
                    transactions.ApplySplits(parent.Id, removedSplits);
                throw;
            }

            if (!HasPendingSplits)
                return;

            if (!transactions.TryApplyAsWholeTransfer(parent.Id, rows))
                transactions.ApplySplits(parent.Id, rows);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BindCategories();
            PlaceButtons();
            _description.Focus();
        }

        private void PlaceButtons()
        {
            var width = _footer.ClientSize.Width > 0 ? _footer.ClientSize.Width : _compactClientSize.Width;
            var cancelWidth = Math.Max(_cancel.Width, _cancel.PreferredSize.Width);
            var saveWidth = Math.Max(_save.Width, _save.PreferredSize.Width);
            _cancel.Top = 12;
            _save.Top = 12;
            _cancel.Left = width - 24 - cancelWidth;
            _save.Left = _cancel.Left - saveWidth - 12;
        }

        private void BindCategories()
        {
            var active = _categories.Where(category => category.IsActive).ToList();
            var items = CategoryTreeUi.ComboItems(active, includeSplit: !_lockCategory || _displaySplit);
            if (_categoryId is Guid selectedId && items.All(item => item.CategoryId != selectedId))
            {
                var extra = _categories.FirstOrDefault(category => category.Id == selectedId);
                if (extra is not null)
                {
                    var choice = new CategoryListItem(
                        ExpenseCategoryTree.IndentedName(_categories, extra),
                        extra.Id,
                        CategoryListAction.None);
                    var insertAt = items.FindIndex(item => item.Action == CategoryListAction.NewCategory);
                    if (insertAt >= 0)
                        items.Insert(insertAt, choice);
                    else
                        items.Add(choice);
                }
            }

            _loadingCategories = true;
            _category.DisplayMember = nameof(CategoryListItem.Label);
            _category.DataSource = items;
            var longest = items.Count == 0
                ? 0
                : items.Max(item => TextRenderer.MeasureText(item.Label, _category.Font).Width);
            _category.DropDownWidth = Math.Max(_category.Width, longest + SystemInformation.VerticalScrollBarWidth);
            CategoryTreeUi.ShowAmpersands(_category);

            var showSplit = HasPendingSplits || _displaySplit;
            CategoryListItem? match = showSplit
                ? items.FirstOrDefault(item => item.Action == CategoryListAction.Split)
                : items.FirstOrDefault(item => item.Action == CategoryListAction.None && item.CategoryId == _categoryId);
            match ??= items.FirstOrDefault(item => item.CategoryId == DefaultExpenseCategories.UncategorizedId)
                ?? items.FirstOrDefault(item => item.Action == CategoryListAction.None);
            if (match is not null)
                _category.SelectedItem = match;
            if (!showSplit && match is { Action: CategoryListAction.None, CategoryId: Guid chosen })
                _categoryId ??= chosen;
            _loadingCategories = false;
        }

        private void OnCategoryCommitted(object? sender, EventArgs e)
        {
            if (_loadingCategories || _lockCategory || _category.SelectedItem is not CategoryListItem item)
                return;

            switch (item.Action)
            {
                case CategoryListAction.Split:
                    BeginInvoke(ShowSplits);
                    break;
                case CategoryListAction.NewCategory:
                    BeginInvoke(CreateCategory);
                    break;
                case CategoryListAction.ManageCategories:
                    BeginInvoke(ManageCategories);
                    break;
                default:
                    LeaveSplitMode(item.CategoryId);
                    break;
            }
        }

        private void ShowSplits()
        {
            _splits.ParentAmount = _amount.Value;
            if (!_splits.HasRows)
                _splits.LoadRows(_pendingSplits.Count > 0 ? _pendingSplits : _existingSplits);
            _displaySplit = true;
            _amount.Enabled = !_lockAmount;
            ApplySplitLayout(true);
        }

        private void LeaveSplitMode(Guid? categoryId)
        {
            _displaySplit = false;
            HasPendingSplits = false;
            _pendingSplits = [];
            _categoryId = categoryId;
            _amount.Enabled = !_lockAmount;
            ApplySplitLayout(false);
        }

        private void ApplySplitLayout(bool show)
        {
            _layout.RowStyles[1] = show
                ? new RowStyle(SizeType.Percent, 100F)
                : new RowStyle(SizeType.Absolute, 0F);
            _splits.Visible = show;
            if (_sleeve is not null)
            {
                _sleeve.Visible = !show;
                _sleeveLabel!.Visible = !show;
            }

            _header.Height = _sleeve is not null && !show
                ? _headerHeightWithSleeve
                : _headerHeightWithoutSleeve;
            _layout.RowStyles[0].Height = _header.Height;

            if (show)
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                MaximizeBox = true;
                MinimumSize = new Size(980, 560);
                MaximumSize = Size.Empty;
                ClientSize = new Size(Math.Max(ClientSize.Width, 1100), Math.Max(ClientSize.Height, 680));
            }
            else
            {
                MaximizeBox = false;
                MinimumSize = Size.Empty;
                MaximumSize = Size.Empty;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                ClientSize = _compactClientSize;
            }

            PlaceButtons();
        }

        private void CreateCategory()
        {
            using var editor = new CategoryEditor(new CategoryOrchestrator());
            if (editor.ShowDialog(this) != DialogResult.OK || editor.CreatedCategory is null)
            {
                BindCategories();
                return;
            }

            LeaveSplitMode(editor.CreatedCategory.Id);
            ReloadCategories();
        }

        private void ManageCategories()
        {
            using var manager = new CategoryManager(new CategoryOrchestrator());
            manager.ShowDialog(this);
            ReloadCategories();
        }

        private void ReloadCategories()
        {
            var orchestrator = new CategoryOrchestrator();
            var categories = orchestrator.GetActiveCategories().ToList();
            if (_categoryId is Guid id && categories.All(category => category.Id != id))
            {
                var current = orchestrator.GetCategory(id);
                if (current is not null)
                    categories.Add(current);
            }

            _categories = categories;
            _splits.SetCategories(categories);
            BindCategories();
        }

        private int AddDetails(IReadOnlyList<TransactionDetailLine> details, int y, int margin, int contentWidth)
        {
            y += 4;
            var heading = FieldLabel("Details");
            heading.Left = margin;
            heading.Top = y;
            _header.Controls.Add(heading);
            y += heading.Height + 6;

            const int labelWidth = 120;
            var valueWidth = contentWidth - labelWidth - 12;
            foreach (var line in details)
            {
                var valueSize = TextRenderer.MeasureText(
                    line.Value,
                    HintFont,
                    new Size(valueWidth, int.MaxValue),
                    TextFormatFlags.WordBreak);
                var rowHeight = Math.Max(18, valueSize.Height);
                _header.Controls.Add(new Label
                {
                    Text = line.Label,
                    Font = HintFont,
                    ForeColor = Color.FromArgb(90, 90, 90),
                    AutoSize = false,
                    Left = margin,
                    Top = y,
                    Width = labelWidth,
                    Height = rowHeight
                });
                _header.Controls.Add(new Label
                {
                    Text = line.Value,
                    Font = HintFont,
                    ForeColor = Color.Black,
                    AutoSize = false,
                    Left = margin + labelWidth,
                    Top = y,
                    Width = valueWidth,
                    Height = rowHeight
                });
                y += rowHeight + 4;
            }

            return y + 8;
        }

        private static Label FieldLabel(string text) =>
            new() { Text = text, Font = LabelFont, AutoSize = true };

        private void OnSave(object? sender, EventArgs e)
        {
            if (_amount.Value == 0)
            {
                MessageBox.Show(this, "Amount cannot be zero.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_displaySplit)
            {
                try
                {
                    _splits.EndEdit();
                    var rows = _splits.ToSplitRows();
                    SplitTransactionValidator.Validate(_amount.Value, rows);
                    _pendingSplits = rows;
                    HasPendingSplits = true;
                }
                catch (InvalidOperationException ex)
                {
                    ExceptionDialog.Show(this, Text, ex, icon: MessageBoxIcon.Information);
                    return;
                }
            }
            else
            {
                HasPendingSplits = false;
                _pendingSplits = [];
            }

            Amount = _amount.Value;
            Date = _date.Value.Date;
            Description = _description.Text.Trim();
            CategoryId = _lockedCategoryValue
                ?? (HasPendingSplits
                    ? _categoryId
                    : _category.SelectedItem is CategoryListItem { Action: CategoryListAction.None, CategoryId: Guid id }
                        ? id
                        : _categoryId);
            MortgageSleeve = _chooseMortgageSleeve && !HasPendingSplits && _sleeve?.SelectedIndex == 1
                ? MortgageSleeve.Escrow
                : _chooseMortgageSleeve && !HasPendingSplits
                    ? MortgageSleeve.Loan
                    : MortgageSleeve.None;
            if (_requireCategory && CategoryId is null)
            {
                MessageBox.Show(this, "A category is required.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
