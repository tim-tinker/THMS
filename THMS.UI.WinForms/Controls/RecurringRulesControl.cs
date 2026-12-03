using THMS.Logic.Finance.Recurrence;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.Finance;

namespace THMS.UI.WinForms.Controls
{
    public class RecurringRulesControl : UserControl
    {
        private readonly RecurringRuleOrchestrator _rules = new();
        private readonly AccountOrchestrator _accounts = new();
        private readonly BindingSource _source = new();
        private readonly DataGridView _grid = new();
        private readonly ContextMenuStrip _menu = new();

        public event EventHandler? DataChanged;

        public RecurringRulesControl()
        {
            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Padding = new Padding(8)
            };
            toolbar.Controls.Add(ActionButton("Add", (_, _) => AddRule()));
            var edit = ActionButton("Edit", (_, _) => EditSelected());
            toolbar.Controls.Add(edit);
            var delete = ActionButton("Delete", (_, _) => DeleteSelected());
            delete.Destructive = true;
            toolbar.Controls.Add(delete);

            DataGridViewUtil.EnableDoubleBuffering(_grid);
            _grid.Dock = DockStyle.Fill;
            _grid.Name = "gridRecurringRules";
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.AutoGenerateColumns = false;
            _grid.RowHeadersVisible = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
            _grid.DataSource = _source;
            _grid.Columns.AddRange(
                FillColumn(nameof(RecurringRuleRow.Description), "Description"),
                TextColumn(nameof(RecurringRuleRow.Kind), "Kind"),
                TextColumn(nameof(RecurringRuleRow.Account), "Account"),
                TextColumn(nameof(RecurringRuleRow.To), "To"),
                CurrencyColumn(nameof(RecurringRuleRow.Amount), "Amount"),
                TextColumn(nameof(RecurringRuleRow.Frequency), "Frequency"),
                DateColumn(nameof(RecurringRuleRow.Next), "Next"),
                DateColumn(nameof(RecurringRuleRow.Last), "Last"),
                DateColumn(nameof(RecurringRuleRow.End), "End"),
                TextColumn(nameof(RecurringRuleRow.Active), "Active"));
            _grid.CellFormatting += OnAmountFormatting;
            _grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0)
                    EditSelected();
            };
            _grid.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Delete && !_grid.IsCurrentCellInEditMode)
                {
                    DeleteSelected();
                    e.Handled = true;
                }
            };
            _grid.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Right)
                    return;
                var hit = _grid.HitTest(e.X, e.Y);
                if (hit.RowIndex >= 0 && hit.ColumnIndex >= 0)
                    _grid.CurrentCell = _grid.Rows[hit.RowIndex].Cells[hit.ColumnIndex];
            };
            _grid.ContextMenuStrip = _menu;
            _menu.Opening += (_, e) =>
            {
                _menu.Items.Clear();
                if (Current() is null)
                {
                    e.Cancel = true;
                    return;
                }

                _menu.Items.Add(new ToolStripMenuItem("Edit", null, (_, _) => EditSelected()));
                _menu.Items.Add(new ToolStripMenuItem("Delete", null, (_, _) => DeleteSelected()));
            };

            Controls.Add(_grid);
            Controls.Add(toolbar);
        }

        public void Reload()
        {
            var selected = Current()?.RuleId;
            var names = _accounts.GetAllAccounts().ToDictionary(account => account.Id, account => account.Name);
            var rows = RecurringRuleCatalog.List(
                _rules.GetAllSingleRules(),
                _rules.GetAllTransferRules(),
                names);
            _source.DataSource = rows;
            Reselect(selected);
        }

        private void AddRule()
        {
            using var editor = new RecurringRuleEditor(null);
            if (editor.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Reload();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        private void EditSelected()
        {
            if (Current() is not RecurringRuleRow row)
                return;

            if (row.IsTransfer)
            {
                var rule = _rules.GetTransferRule(row.RuleId);
                if (rule is null)
                {
                    Reload();
                    return;
                }

                using var editor = new RecurringRuleEditor(rule.FromAccountId, existingTransfer: rule);
                if (editor.ShowDialog(FindForm()) != DialogResult.OK)
                    return;
            }
            else
            {
                var rule = _rules.GetSingleRule(row.RuleId);
                if (rule is null)
                {
                    Reload();
                    return;
                }

                using var editor = new RecurringRuleEditor(rule.AccountId, rule);
                if (editor.ShowDialog(FindForm()) != DialogResult.OK)
                    return;
            }

            Reload();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        private void DeleteSelected()
        {
            if (Current() is not RecurringRuleRow row)
                return;

            var name = string.IsNullOrWhiteSpace(row.Description) ? "this rule" : row.Description;
            if (MessageBox.Show(
                    FindForm(),
                    $"Delete '{name}'? The scheduled bill for this rule is removed too.",
                    "Delete",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            if (row.IsTransfer)
                _rules.DeleteTransferRule(row.RuleId);
            else
                _rules.DeleteSingleRule(row.RuleId);

            Reload();
            DataChanged?.Invoke(this, EventArgs.Empty);
        }

        private RecurringRuleRow? Current() =>
            _grid.CurrentRow?.DataBoundItem as RecurringRuleRow;

        private void Reselect(Guid? ruleId)
        {
            if (ruleId is not Guid id)
                return;
            for (var i = 0; i < _grid.Rows.Count; i++)
            {
                if (_grid.Rows[i].DataBoundItem is RecurringRuleRow row && row.RuleId == id)
                {
                    _grid.CurrentCell = _grid.Rows[i].Cells[0];
                    return;
                }
            }
        }

        private static void OnAmountFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (sender is not DataGridView grid)
                return;
            if (grid.Columns[e.ColumnIndex].DataPropertyName != nameof(RecurringRuleRow.Amount))
                return;
            if (e.Value is decimal amount && amount < 0)
                e.CellStyle.ForeColor = Color.Firebrick;
        }

        private static ThmsButton ActionButton(string text, EventHandler onClick)
        {
            var button = new ThmsButton { Text = text, Margin = new Padding(0, 4, 8, 4) };
            button.Click += onClick;
            return button;
        }

        private static DataGridViewTextBoxColumn FillColumn(string property, string header) =>
            new()
            {
                DataPropertyName = property,
                HeaderText = header,
                Name = property,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                MinimumWidth = 160,
                ReadOnly = true
            };

        private static DataGridViewTextBoxColumn TextColumn(string property, string header) =>
            new()
            {
                DataPropertyName = property,
                HeaderText = header,
                Name = property,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells,
                ReadOnly = true
            };

        private static DataGridViewTextBoxColumn CurrencyColumn(string property, string header)
        {
            var column = TextColumn(property, header);
            column.DefaultCellStyle.Format = "c2";
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            return column;
        }

        private static DataGridViewTextBoxColumn DateColumn(string property, string header)
        {
            var column = TextColumn(property, header);
            column.DefaultCellStyle.Format = "d";
            column.DefaultCellStyle.NullValue = "";
            return column;
        }
    }
}
