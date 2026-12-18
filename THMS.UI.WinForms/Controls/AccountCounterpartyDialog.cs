using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class AccountCounterpartyDialog : Form
    {
        private readonly ComboBox _counterparty = new();
        private readonly NumericUpDown _amount = new();
        private readonly DateTimePicker _date = new();
        private readonly ThmsTextBox _description = new();
        private readonly ComboBox? _category;
        private bool _categoryChosen;

        public Guid CounterpartyAccountId { get; private set; }
        public decimal Amount { get; private set; }
        public DateTime Date { get; private set; }
        public string Description { get; private set; } = "";
        public Guid? CategoryId { get; private set; }

        public static Guid DefaultCategoryId(Account? destination) =>
            destination is UntrackedAccount
                ? DefaultExpenseCategories.UncategorizedId
                : DefaultExpenseCategories.TransferId;

        public AccountCounterpartyDialog(
            string title,
            string counterpartyLabel,
            IReadOnlyList<Account> counterparties,
            Guid? preferredCounterpartyId = null,
            decimal? defaultAmount = null,
            DateTime? defaultDate = null,
            string? defaultDescription = null,
            IReadOnlyList<ExpenseCategory>? categories = null)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(460, categories is null ? 276 : 316);

            var y = 16;
            Controls.Add(LabelAt(counterpartyLabel, 16, y));
            _counterparty.Left = 140;
            _counterparty.Top = y;
            _counterparty.Width = 280;
            _counterparty.DropDownStyle = ComboBoxStyle.DropDownList;
            _counterparty.DisplayMember = nameof(Account.Name);
            _counterparty.ValueMember = nameof(Account.Id);
            var items = counterparties.ToList();
            _counterparty.DataSource = items;
            if (preferredCounterpartyId is Guid id)
                _counterparty.SelectedItem = items.FirstOrDefault(a => a.Id == id) ?? items.FirstOrDefault();
            Controls.Add(_counterparty);
            y += 40;

            Controls.Add(LabelAt("Amount", 16, y));
            _amount.Left = 140;
            _amount.Top = y;
            _amount.Width = 280;
            _amount.DecimalPlaces = 2;
            _amount.Minimum = 0.01m;
            _amount.Maximum = 1_000_000;
            if (defaultAmount is decimal amount && amount >= _amount.Minimum)
                _amount.Value = Math.Min(amount, _amount.Maximum);
            Controls.Add(_amount);
            y += 40;

            Controls.Add(LabelAt("Date", 16, y));
            _date.Left = 140;
            _date.Top = y;
            _date.Width = 280;
            _date.Format = DateTimePickerFormat.Short;
            _date.Value = defaultDate is DateTime date && date.Year > 1 ? date.Date : DateTime.Today;
            Controls.Add(_date);
            y += 40;

            Controls.Add(LabelAt("Description", 16, y));
            _description.Left = 140;
            _description.Top = y;
            _description.Width = 280;
            _description.Text = defaultDescription ?? "";
            Controls.Add(_description);
            y += 40;

            if (categories is not null)
            {
                Controls.Add(LabelAt("Category", 16, y));
                _category = new ComboBox { Left = 140, Top = y, Width = 280 };
                CategoryTreeUi.BindAssignableCategories(_category, categories, DefaultExpenseCategories.TransferId);
                _category.SelectionChangeCommitted += (_, _) => _categoryChosen = true;
                Controls.Add(_category);
            }

            _counterparty.SelectedIndexChanged += (_, _) => ApplyDefaultCategory();
            ApplyDefaultCategory();

            var save = new ThmsButton { Text = "Save", Left = 220, Top = categories is null ? 204 : 244 };
            save.Click += OnSave;
            var cancel = new ThmsButton { Text = "Cancel", Left = 330, Top = categories is null ? 204 : 244 };
            cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private static Label LabelAt(string text, int left, int top) =>
            new() { Text = text, Left = left, Top = top + 4, AutoSize = true };

        private void OnSave(object? sender, EventArgs e)
        {
            if (_counterparty.SelectedItem is not Account counterparty)
            {
                MessageBox.Show(this, "Select an account.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            CounterpartyAccountId = counterparty.Id;
            Amount = _amount.Value;
            Date = _date.Value.Date;
            Description = _description.Text.Trim();
            CategoryId = _category?.SelectedItem is CategoryListItem item ? item.CategoryId : null;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ApplyDefaultCategory()
        {
            if (_category is null || _categoryChosen)
                return;

            var id = DefaultCategoryId(_counterparty.SelectedItem as Account);
            var match = _category.Items.OfType<CategoryListItem>().FirstOrDefault(item => item.CategoryId == id)
                ?? _category.Items.OfType<CategoryListItem>()
                    .FirstOrDefault(item => item.CategoryId == DefaultExpenseCategories.UncategorizedId);
            if (match is not null)
                _category.SelectedItem = match;
        }
    }
}
