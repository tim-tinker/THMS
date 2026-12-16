using THMS.Domain.Finance.Accounts;
using THMS.Domain.Finance.Transactions;
using THMS.Logic.Finance.Transactions;

namespace THMS.UI.WinForms.Controls
{
    public class SplitTransactionEditor : Form
    {
        private readonly SplitRowsEditor _splits;

        public List<SplitTransactionRow> Result { get; private set; } = [];

        public SplitTransactionEditor()
            : this("Transaction", 0, [], [], [])
        {
        }

        public SplitTransactionEditor(
            string parentDescription,
            decimal parentAmount,
            IEnumerable<SplitTransactionRow> existing,
            IReadOnlyList<ExpenseCategory> categories,
            IReadOnlyList<Account> accounts,
            Guid? fundingAccountId = null)
        {
            _splits = new SplitRowsEditor(categories, accounts, fundingAccountId)
            {
                ParentAmount = parentAmount
            };
            _splits.LoadRows(existing);
            InitializeLayout(parentDescription, parentAmount);
        }

        public List<SplitTransactionRow> ToSplitRows() =>
            _splits.ToSplitRows();

        private void InitializeLayout(string parentDescription, decimal parentAmount)
        {
            Text = "Split Transaction";
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1280, 480);
            MinimumSize = new Size(860, 320);

            var header = new Label
            {
                AutoEllipsis = true,
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(12, 6, 12, 0),
                Text = $"{parentDescription}  •  {parentAmount:c2}",
                TextAlign = ContentAlignment.MiddleLeft
            };

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(12, 12, 12, 16),
                WrapContents = true
            };
            var cancel = new ThmsButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var ok = new ThmsButton { Text = "OK" };
            ok.Click += (_, _) => OnOk();
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            Controls.Add(_splits);
            Controls.Add(buttons);
            Controls.Add(header);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void OnOk()
        {
            _splits.EndEdit();
            try
            {
                var splits = _splits.ToSplitRows();
                SplitTransactionValidator.Validate(_splits.ParentAmount, splits);
                Result = splits;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (InvalidOperationException ex)
            {
                ExceptionDialog.Show(this, "Split Transaction", ex, icon: MessageBoxIcon.Information);
            }
        }
    }
}
