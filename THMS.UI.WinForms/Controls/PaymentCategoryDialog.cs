using THMS.Domain.Finance.Transactions;

namespace THMS.UI.WinForms.Controls
{
    internal sealed class PaymentCategoryDialog : Form
    {
        private readonly ComboBox _category = new();

        public Guid CategoryId { get; private set; }

        public PaymentCategoryDialog(
            string accountName,
            IReadOnlyList<ExpenseCategory> categories,
            Guid? categoryId)
        {
            Text = string.IsNullOrWhiteSpace(accountName) ? "Pay" : $"Pay {accountName}";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(460, 140);

            var label = new Label
            {
                Text = "Category",
                AutoSize = true,
                Location = new Point(16, 20)
            };
            CategoryTreeUi.BindAssignableCategories(_category, categories, categoryId);
            _category.Location = new Point(16, 44);
            _category.Width = 428;

            var save = new ThmsButton { Text = "Save" };
            save.Click += (_, _) => OnSave();
            var cancel = new ThmsButton { Text = "Cancel" };
            cancel.Click += (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            cancel.Location = new Point(ClientSize.Width - 16 - cancel.PreferredSize.Width, 88);
            save.Location = new Point(cancel.Left - 12 - save.PreferredSize.Width, 88);

            Controls.Add(label);
            Controls.Add(_category);
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private void OnSave()
        {
            if (_category.SelectedItem is not CategoryListItem { CategoryId: Guid categoryId })
            {
                MessageBox.Show(this, "Select a category.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            CategoryId = categoryId;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
