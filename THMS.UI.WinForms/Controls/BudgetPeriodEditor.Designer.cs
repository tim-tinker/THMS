namespace THMS.UI.WinForms.Controls
{
    partial class BudgetPeriodEditor
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            lblPeriodCaption = new Label();
            lblPeriod = new Label();
            lblStarting = new Label();
            numStarting = new NumericUpDown();
            btnTransfer = new ThmsButton();
            lblBudgetAmount = new Label();
            numBudgetAmount = new NumericUpDown();
            lblActual = new Label();
            txtActual = new ThmsTextBox();
            lblRemaining = new Label();
            txtRemaining = new ThmsTextBox();
            lblRecommended = new Label();
            txtRecommended = new ThmsTextBox();
            pnlButtons = new Panel();
            btnEditBudget = new ThmsButton();
            btnSave = new ThmsButton();
            btnClose = new ThmsButton();
            ((System.ComponentModel.ISupportInitialize)numStarting).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numBudgetAmount).BeginInit();
            pnlButtons.SuspendLayout();
            SuspendLayout();
            lblPeriodCaption.AutoSize = true;
            lblPeriodCaption.Location = new Point(20, 20);
            lblPeriodCaption.Text = "Period:";
            lblPeriod.AutoSize = true;
            lblPeriod.Location = new Point(150, 20);
            lblPeriod.Name = "lblPeriod";
            lblStarting.AutoSize = true;
            lblStarting.Location = new Point(20, 56);
            lblStarting.Text = "Starting Balance:";
            numStarting.DecimalPlaces = 2;
            numStarting.Location = new Point(150, 52);
            numStarting.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numStarting.Minimum = new decimal(new int[] { 100000000, 0, 0, -2147483648 });
            numStarting.Name = "numStarting";
            numStarting.Size = new Size(220, 23);
            btnTransfer.Location = new Point(380, 50);
            btnTransfer.Name = "btnTransfer";
            btnTransfer.Size = new Size(90, 26);
            btnTransfer.Text = "Transfer...";
            btnTransfer.Click += OnTransfer;
            btnEditBudget.Location = new Point(380, 16);
            btnEditBudget.Name = "btnEditBudget";
            btnEditBudget.Size = new Size(90, 26);
            btnEditBudget.Text = "Edit Budget";
            btnEditBudget.Click += OnEditBudget;
            lblBudgetAmount.AutoSize = true;
            lblBudgetAmount.Location = new Point(20, 92);
            lblBudgetAmount.Text = "Budget Amount:";
            numBudgetAmount.DecimalPlaces = 2;
            numBudgetAmount.Location = new Point(150, 88);
            numBudgetAmount.Maximum = new decimal(new int[] { 100000000, 0, 0, 0 });
            numBudgetAmount.Minimum = new decimal(new int[] { 100000000, 0, 0, -2147483648 });
            numBudgetAmount.Name = "numBudgetAmount";
            numBudgetAmount.Size = new Size(220, 23);
            lblActual.AutoSize = true;
            lblActual.Location = new Point(20, 128);
            lblActual.Text = "Actual Expenses:";
            txtActual.Location = new Point(150, 124);
            txtActual.Name = "txtActual";
            txtActual.ReadOnly = true;
            txtActual.Size = new Size(220, 23);
            lblRemaining.AutoSize = true;
            lblRemaining.Location = new Point(20, 164);
            lblRemaining.Text = "Remaining:";
            txtRemaining.Location = new Point(150, 160);
            txtRemaining.Name = "txtRemaining";
            txtRemaining.ReadOnly = true;
            txtRemaining.Size = new Size(220, 23);
            lblRecommended.AutoSize = true;
            lblRecommended.Location = new Point(20, 200);
            lblRecommended.Text = "Recommended:";
            txtRecommended.Location = new Point(150, 196);
            txtRecommended.Name = "txtRecommended";
            txtRecommended.ReadOnly = true;
            txtRecommended.Size = new Size(220, 23);
            pnlButtons.Controls.Add(btnSave);
            pnlButtons.Controls.Add(btnClose);
            pnlButtons.Dock = DockStyle.Bottom;
            pnlButtons.Height = 80;
            btnSave.Location = new Point(12, 12);
            btnSave.Name = "btnSave";
            btnSave.Size = new Size(90, 36);
            btnSave.Text = "Save";
            btnSave.Click += OnSave;
            btnClose.Location = new Point(400, 12);
            btnClose.Name = "btnClose";
            btnClose.Size = new Size(80, 36);
            btnClose.Text = "Close";
            btnClose.Click += OnClose;
            AcceptButton = btnSave;
            CancelButton = btnClose;
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(500, 320);
            Controls.Add(lblPeriodCaption);
            Controls.Add(lblPeriod);
            Controls.Add(btnEditBudget);
            Controls.Add(lblStarting);
            Controls.Add(numStarting);
            Controls.Add(btnTransfer);
            Controls.Add(lblBudgetAmount);
            Controls.Add(numBudgetAmount);
            Controls.Add(lblActual);
            Controls.Add(txtActual);
            Controls.Add(lblRemaining);
            Controls.Add(txtRemaining);
            Controls.Add(lblRecommended);
            Controls.Add(txtRecommended);
            Controls.Add(pnlButtons);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "BudgetPeriodEditor";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Budget Period";
            ((System.ComponentModel.ISupportInitialize)numStarting).EndInit();
            ((System.ComponentModel.ISupportInitialize)numBudgetAmount).EndInit();
            pnlButtons.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Label lblPeriodCaption;
        private Label lblPeriod;
        private Label lblStarting;
        private NumericUpDown numStarting;
        private ThmsButton btnTransfer;
        private ThmsButton btnEditBudget;
        private Label lblBudgetAmount;
        private NumericUpDown numBudgetAmount;
        private Label lblActual;
        private ThmsTextBox txtActual;
        private Label lblRemaining;
        private ThmsTextBox txtRemaining;
        private Label lblRecommended;
        private ThmsTextBox txtRecommended;
        private Panel pnlButtons;
        private ThmsButton btnSave;
        private ThmsButton btnClose;
    }
}
