using System.ComponentModel;
using THMS.Domain.Finance.Transactions;
using THMS.Domain.HealthCare;
using THMS.Logic.HealthCare;
using THMS.Logic.Orchestrators;
using THMS.Logic.Orchestrators.Finance;
using THMS.Logic.ViewModels.HealthCare;
using THMS.UI.WinForms.Controls;

namespace THMS.UI.WinForms
{
    public class HealthCareForm : BaseEmbeddedForm
    {
        private readonly HealthCareOrchestrator _care;
        private readonly TransactionOrchestrator _transactions;
        private readonly AccountOrchestrator _accounts;
        private readonly HouseholdPersonOrchestrator _people;
        private readonly DataGridView _years = Grid("AnnualSummary");
        private readonly DataGridView _activities = Grid("Activities");
        private readonly DataGridView _claims = Grid("ActivityClaims");
        private readonly DataGridView _payments = Grid("ActivityPayments");
        private readonly DataGridView _uncovered = Grid("UncoveredExpenses");
        private readonly DataGridView _unattached = Grid("UnattachedClaims");
        private readonly DataGridView _queue = Grid("ReimbursementQueue");
        private readonly DataGridView _queueRequests = Grid("ReimbursementRequests");
        private readonly DataGridView _records = Grid("ReimbursementRecords");
        private readonly DataGridView _recordActivities = Grid("ReimbursementActivities");
        private readonly CheckBox _noClaim = new() { Name = "NoClaimExpected", Text = "No claim expected", AutoSize = true, Margin = new Padding(12, 8, 8, 0) };
        private const string UnattachedHintText = "Drop a claim-summary CSV here. Map the columns; the same headings are remembered. Right-click a row to create an activity or link it to an existing one.";
        private readonly Label _unattachedHint = Hint(UnattachedHintText);
        private readonly ThmsButton _deleteActivity = new() { Text = "Delete", Name = "DeleteActivity" };
        private readonly ThmsButton _unlinkClaim = new() { Text = "Unlink", Name = "UnlinkClaim" };
        private readonly ThmsButton _linkPayment = new() { Text = "Find payment", Name = "FindPayment" };
        private readonly ThmsButton _editPayment = new() { Text = "Edit", Name = "EditPayment" };
        private readonly ThmsButton _removePayment = new() { Text = "Remove", Name = "RemovePayment" };
        private readonly ThmsButton _addUncovered = new() { Text = "Add", Name = "AddUncovered" };
        private readonly ThmsButton _removeUncovered = new() { Text = "Remove", Name = "RemoveUncovered" };
        private readonly ThmsButton _request = new() { Text = "Request", Name = "RequestReimbursement" };
        private readonly ThmsButton _reconcile = new() { Text = "Reconcile", Name = "ReconcileReimbursement" };
        private readonly ThmsButton _removeRequest = new() { Text = "Remove", Name = "RemoveRequest" };
        private readonly ThmsButton _applyToActivity = new() { Text = "Apply to activity", Name = "ApplyUnaccounted" };
        private HealthCareScreen _screen = HealthCareScreen.Empty;
        private Dictionary<Guid, CareTransactionChoice> _transactionIndex = [];
        private Dictionary<Guid, string>? _accountNames;
        private bool _transactionsLoaded;
        private bool _suspend;
        private bool _loading;
        private bool _splitsReady;
        private bool _layingOut;
        private readonly SplitContainer _yearSplit = Splitter(Orientation.Horizontal, "YearSplit");
        private readonly SplitContainer _bandSplit = Splitter(Orientation.Horizontal, "BandSplit");
        private readonly SplitContainer _claimSplit = Splitter(Orientation.Vertical, "ClaimSplit");
        private readonly SplitContainer _paymentSplit = Splitter(Orientation.Vertical, "PaymentSplit");
        private readonly SplitContainer _recordSplit = Splitter(Orientation.Horizontal, "RecordSplit");
        private readonly SplitContainer _queueSplit = Splitter(Orientation.Horizontal, "QueueSplit");
        private int? _keepYear;
        private Guid? _keepActivity;
        private Guid? _keepClaim;
        private Guid? _keepUnattached;
        private Guid? _keepPayment;
        private Guid? _keepUncovered;
        private Guid? _keepRequest;
        private Guid? _keepDeposit;
        private Guid? _keepQueueActivity;

        public HealthCareForm()
            : this(new HealthCareOrchestrator(), new TransactionOrchestrator(), new AccountOrchestrator(), new HouseholdPersonOrchestrator())
        {
        }

        internal HealthCareForm(
            HealthCareOrchestrator care,
            TransactionOrchestrator transactions,
            AccountOrchestrator accounts,
            HouseholdPersonOrchestrator people)
        {
            _care = care;
            _transactions = transactions;
            _accounts = accounts;
            _people = people;
            Text = "Health Care";
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.White;

            var activityCount = Column(nameof(CareYearRow.Activities), "Activities");
            activityCount.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _years.Columns.AddRange(
                Column(nameof(CareYearRow.Year), "Year"),
                activityCount,
                Money(nameof(CareYearRow.Billed), "Billed"),
                Money(nameof(CareYearRow.PlanPaid), "Plan paid"),
                Money(nameof(CareYearRow.PatientResponsibility), "Patient responsibility"),
                Money(nameof(CareYearRow.Paid), "Paid"),
                Money(nameof(CareYearRow.Uncovered), "Uncovered"));
            _years.CurrentCellChanged += (_, _) => { if (!_suspend) ShowActivities(); };

            _activities.Columns.AddRange(
                Date(nameof(CareActivityRow.Date), "Date"),
                Column(nameof(CareActivityRow.Person), "Person"),
                Column(nameof(CareActivityRow.Kind), "Type"),
                Fill(nameof(CareActivityRow.Description), "Description"),
                Column(nameof(CareActivityRow.Claims), "Claims"),
                ActivityAmount(nameof(CareActivityRow.Cost), "Cost"),
                ActivityAmount(nameof(CareActivityRow.Paid), "Paid"),
                Money(nameof(CareActivityRow.Uncovered), "Uncovered"),
                Fill(nameof(CareActivityRow.Status), "Status"));
            _activities.SelectionChanged += (_, _) => { if (!_suspend) ShowDetail(); };
            _activities.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditActivity(); };

            AddClaimColumns(_claims);
            AddClaimColumns(_unattached);
            _claims.SelectionChanged += (_, _) => UpdateActions();
            _unattached.MouseDown += OnUnattachedMouseDown;

            _payments.Columns.AddRange(
                Date(nameof(PaymentRow.Date), "Date"),
                Column(nameof(PaymentRow.Account), "Account"),
                Fill(nameof(PaymentRow.Description), "Description"),
                Money(nameof(PaymentRow.Amount), "Applied"));
            _payments.SelectionChanged += (_, _) => UpdateActions();
            _payments.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) EditPayment(); };

            _uncovered.Columns.AddRange(
                Fill(nameof(CareUncoveredExpense.Description), "Description"),
                Money(nameof(CareUncoveredExpense.Amount), "Amount"));
            _uncovered.SelectionChanged += (_, _) => UpdateActions();

            _queue.Columns.AddRange(
                Date(nameof(CareQueueActivity.Date), "Date"),
                Column(nameof(CareQueueActivity.Person), "Person"),
                Fill(nameof(CareQueueActivity.Description), "Description"),
                Money(nameof(CareQueueActivity.Amount), "Amount"),
                Fill(nameof(CareQueueActivity.Status), "Status"));
            _queue.SelectionChanged += (_, _) => { if (!_suspend) ShowQueueRequests(); };
            _queue.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) RequestReimbursement(); };

            _queueRequests.Columns.AddRange(
                Date(nameof(CareQueueRow.RequestedOn), "Requested"),
                Date(nameof(CareQueueRow.DepositOn), "Deposit"),
                Money(nameof(CareQueueRow.Amount), "Amount"),
                Column(nameof(CareQueueRow.Status), "Status"),
                Column(nameof(CareQueueRow.Account), "Account"),
                Fill(nameof(CareQueueRow.Notes), "Notes"));
            _queueRequests.SelectionChanged += (_, _) => { if (!_suspend) UpdateActions(); };
            _queueRequests.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && SelectedRequest()?.Kind == CareQueueKind.Requested)
                    Reconcile();
            };

            _records.Columns.AddRange(
                Date(nameof(CareReimbursementRecord.Date), "Date"),
                Money(nameof(CareReimbursementRecord.Received), "Received"),
                Money(nameof(CareReimbursementRecord.Assigned), "Assigned"),
                Money(nameof(CareReimbursementRecord.Unaccounted), "Unaccounted"),
                Fill(nameof(CareReimbursementRecord.Account), "Account"));
            foreach (var name in new[]
            {
                nameof(CareReimbursementRecord.Received),
                nameof(CareReimbursementRecord.Assigned),
                nameof(CareReimbursementRecord.Unaccounted)
            })
                _records.Columns[name]!.FillWeight = 120;
            _records.SelectionChanged += (_, _) => { if (!_suspend) ShowRecordActivities(); };
            _records.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ApplyToActivity(); };

            _recordActivities.Columns.AddRange(
                Date(nameof(CareReimbursementActivity.Date), "Date"),
                Money(nameof(CareReimbursementActivity.Assigned), "Assigned"),
                Money(nameof(CareReimbursementActivity.Total), "Total"),
                Column(nameof(CareReimbursementActivity.Person), "Person"),
                Fill(nameof(CareReimbursementActivity.Description), "Description"));

            var addActivity = new ThmsButton { Text = "Add activity", Name = "AddActivity" };
            addActivity.Click += (_, _) => AddActivity();
            _deleteActivity.Click += (_, _) => DeleteActivity();
            _noClaim.CheckedChanged += (_, _) =>
            {
                if (_suspend || SelectedActivity() is not CareActivityRow row)
                    return;
                Keep(row);
                Run(() => _care.SetExpectsClaim(row.Id, !_noClaim.Checked));
            };
            _unlinkClaim.Click += (_, _) => { if (SelectedClaim() is CareClaim claim) Run(() => _care.UnlinkClaim(claim.Id)); };
            _linkPayment.Click += (_, _) => LinkPayment();
            _editPayment.Click += (_, _) => EditPayment();
            _removePayment.Click += (_, _) => { if (SelectedPayment() is PaymentRow row) Run(() => _care.RemovePayment(row.Id)); };
            _addUncovered.Click += (_, _) => AddUncovered();
            _removeUncovered.Click += (_, _) => { if (SelectedUncovered() is CareUncoveredExpense expense) Run(() => _care.RemoveUncoveredExpense(expense.Id)); };
            _request.Click += (_, _) => RequestReimbursement();
            _reconcile.Click += (_, _) => Reconcile();
            _removeRequest.Click += (_, _) =>
            {
                if (SelectedRequest()?.RequestId is not Guid id)
                    return;
                _keepQueueActivity = SelectedQueueActivity()?.ActivityId;
                Run(() => _care.RemoveRequest(id));
            };
            _applyToActivity.Click += (_, _) => ApplyToActivity();

            var activityButtons = ButtonBar(addActivity, _deleteActivity);
            activityButtons.Controls.Add(_noClaim);
            var years = Section(
                "Annual summary",
                "One row per year. The activities below are for the selected year.",
                _years,
                null);
            var activities = Section(
                null,
                "A visit or a purchase for the selected year. Double-click to edit. Attach claims and payments below.",
                _activities,
                activityButtons);
            var claims = Section(
                "Claims",
                "Attached by you. The provider text does not have to match the activity.",
                _claims,
                ButtonBar(_unlinkClaim));
            var payments = Section(
                "Payments",
                "Find a card charge in the register. Link it to the selected activity, or create the activity from it. The amount to apply is limited to what is left of the charge. Double-click a payment to change the amount applied.",
                _payments,
                ButtonBar(_linkPayment, _editPayment, _removePayment));
            var uncovered = Section(
                "Uncovered expenses",
                "A portion the claim never mentions, such as a special lens.",
                _uncovered,
                ButtonBar(_addUncovered, _removeUncovered));
            var unattached = Section(null, _unattachedHint, _unattached, null);
            var queue = Section(
                null,
                "Each activity. Request the amount that is still ready.",
                _queue,
                ButtonBar(_request));
            var queueRequests = Section(
                null,
                "Requests for the selected activity. Deposit is the date the money arrived.",
                _queueRequests,
                ButtonBar(_reconcile, _removeRequest));
            Host(_queueSplit.Panel1, queue);
            Host(_queueSplit.Panel2, queueRequests);
            var records = Section(
                null,
                "Each deposit you reconciled. Unaccounted is money already received that still needs an activity.",
                _records,
                ButtonBar(_applyToActivity));
            var recordActivities = Section(
                null,
                "Activities covered by the selected deposit.",
                _recordActivities,
                null);
            Host(_recordSplit.Panel1, records);
            Host(_recordSplit.Panel2, recordActivities);
            var reimbursementTabs = new ThmsTabControl { Name = "ReimbursementTabs", Dock = DockStyle.Fill, MaxTabWidth = 160 };
            reimbursementTabs.TabPages.Add(Page("Queue", _queueSplit));
            reimbursementTabs.TabPages.Add(Page("Records", _recordSplit));
            reimbursementTabs.SelectedIndexChanged += (_, _) =>
            {
                if (reimbursementTabs.SelectedTab?.Name == "Queue")
                    ApplySplit(_queueSplit, 1, 1, 120);
                if (reimbursementTabs.SelectedTab?.Name == "Records")
                    ApplySplit(_recordSplit, 1, 1, 120);
            };

            EnableDrop(unattached);
            EnableDrop(_unattached);

            Host(_yearSplit.Panel1, years);
            Host(_yearSplit.Panel2, _bandSplit);
            Host(_bandSplit.Panel1, activities);
            Host(_claimSplit.Panel1, claims);
            Host(_paymentSplit.Panel1, payments);
            Host(_paymentSplit.Panel2, uncovered);
            Host(_claimSplit.Panel2, _paymentSplit);
            Host(_bandSplit.Panel2, _claimSplit);

            var tabs = new ThmsTabControl { Name = "HealthCareTabs", Dock = DockStyle.Fill, MaxTabWidth = 220 };
            tabs.TabPages.Add(Page("Activities", _yearSplit));
            tabs.TabPages.Add(Page("Unattached Claims", unattached));
            tabs.TabPages.Add(Page("Reimbursements", reimbursementTabs));
            Controls.Add(tabs);

            VisibleChanged += (_, _) =>
            {
                if (Visible)
                    Reload();
            };
        }

        private void AddActivity()
        {
            using var dialog = new CareActivityDialog(null, _people.GetAll());
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(dialog.Activity);
            Run(() => _care.SaveActivity(dialog.Activity));
        }

        private void EditActivity()
        {
            if (SelectedActivity() is not CareActivityRow row)
                return;
            var activity = _care.GetActivity(row.Id);
            if (activity is null)
                return;
            using var dialog = new CareActivityDialog(activity, _people.GetAll());
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(dialog.Activity);
            Run(() => _care.SaveActivity(dialog.Activity));
        }

        private void DeleteActivity()
        {
            if (SelectedActivity() is not CareActivityRow row)
                return;
            var answer = MessageBox.Show(
                FindForm(),
                $"Delete {row.Description}? Linked claims return to the unattached list.",
                "Health Care",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information);
            if (answer != DialogResult.OK)
                return;
            _keepActivity = null;
            Run(() => _care.DeleteActivity(row.Id));
        }

        private void OnUnattachedMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right)
                return;

            var hit = _unattached.HitTest(e.X, e.Y);
            if (hit.RowIndex >= 0)
                DataGridViewUtil.SelectOnlyCell(_unattached, hit.RowIndex, hit.ColumnIndex >= 0 ? hit.ColumnIndex : 0);

            var location = e.Location;
            BeginInvoke(() => ShowUnattachedMenu(location));
        }

        private void ShowUnattachedMenu(Point location)
        {
            if (IsDisposed || _unattached.IsDisposed)
                return;

            var claim = SelectedUnattached();
            var menu = new ContextMenuStrip();
            var create = new ToolStripMenuItem("Create activity") { Name = "CreateActivity", Enabled = claim is not null };
            create.Click += (_, _) => CreateActivityFromClaim();
            var link = new ToolStripMenuItem("Link to existing activity") { Name = "LinkToActivity", Enabled = claim is not null };
            link.Click += (_, _) => LinkClaimToActivity();
            menu.Items.Add(create);
            menu.Items.Add(link);
            GridCsvExport.AddCommand(menu, _unattached);
            menu.Closed += (_, _) =>
            {
                if (IsDisposed || !IsHandleCreated)
                    menu.Dispose();
                else
                    BeginInvoke(menu.Dispose);
            };
            menu.Show(_unattached, location);
        }

        private void LinkClaimToActivity()
        {
            if (SelectedUnattached() is not CareClaim claim)
                return;
            using var dialog = new CareLinkActivityDialog(claim, _screen.Activities);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK || dialog.ActivityId is not Guid activityId)
                return;
            Keep(activityId);
            _keepClaim = claim.Id;
            Run(() => _care.LinkClaim(claim.Id, activityId));
        }

        private void CreateActivityFromClaim()
        {
            if (SelectedUnattached() is not CareClaim claim)
                return;
            var draft = new CareActivity
            {
                PersonName = PersonFromPatient(claim.Patient),
                OccurredOn = claim.ServiceDate,
                Description = claim.Provider,
                Kind = CareActivityKind.Medical,
                ExpectsClaim = true
            };
            using var dialog = new CareActivityDialog(draft, _people.GetAll(), creating: true);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(dialog.Activity);
            _keepClaim = claim.Id;
            Run(() =>
            {
                _care.SaveActivity(dialog.Activity);
                _care.LinkClaim(claim.Id, dialog.Activity.Id);
            });
        }

        private void LinkPayment()
        {
            var activity = SelectedActivity();
            var (from, through) = PaymentWindow(activity?.Date);
            var accounts = _accounts.GetAllAccounts()
                .GroupBy(account => account.Id)
                .Select(group => group.First())
                .ToList();
            var names = accounts.ToDictionary(account => account.Id, account => account.Name ?? "");
            _accountNames ??= names;
            using var dialog = new CareTransactionDialog(
                (rangeStart, rangeEnd, accountId) => LoadPaymentChoices(rangeStart, rangeEnd, accountId, names),
                from,
                through,
                accounts,
                canLink: activity is not null,
                AuditActivities);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            if (dialog.CreateActivity)
            {
                CreateActivityFromPayment(dialog);
                return;
            }

            if (activity is null)
                return;
            Keep(activity);
            Run(() => _care.LinkPayment(activity.Id, dialog.TransactionId, dialog.Amount, dialog.TransactionAmount));
        }

        private void EditPayment()
        {
            if (SelectedPayment() is not PaymentRow row)
                return;
            var payment = _screen.Payments.FirstOrDefault(item => item.Id == row.Id);
            if (payment is null)
                return;
            var charge = ChargeAmount(payment.TransactionId);
            var others = CarePaymentAllocation.Cents(_screen.Payments
                .Where(item => item.TransactionId == payment.TransactionId && item.Id != payment.Id)
                .Sum(item => item.Amount));
            var described = DescribeTransaction(payment.TransactionId);
            using var dialog = new CarePaymentAmountDialog(
                described?.Date ?? row.Date,
                described?.Account ?? row.Account,
                described?.Description ?? row.Description,
                charge,
                row.Amount,
                others);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            if (SelectedActivity() is CareActivityRow selected)
                Keep(selected);
            _keepPayment = row.Id;
            Run(() => _care.UpdatePaymentAmount(row.Id, dialog.Amount, charge));
        }

        private void CreateActivityFromPayment(CareTransactionDialog payment)
        {
            var draft = new CareActivity
            {
                OccurredOn = payment.TransactionDate,
                Description = payment.TransactionDescription,
                Kind = CareActivityKind.Medical,
                ExpectsClaim = true
            };
            using var dialog = new CareActivityDialog(draft, _people.GetAll(), creating: true);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(dialog.Activity);
            Run(() =>
            {
                _care.SaveActivity(dialog.Activity);
                _care.LinkPayment(dialog.Activity.Id, payment.TransactionId, payment.Amount, payment.TransactionAmount);
            });
        }

        private string PersonFromPatient(string patient)
        {
            var match = _people.GetAll()
                .OrderByDescending(person => person.Name.Length)
                .FirstOrDefault(person =>
                    person.Name.Length > 0
                    && patient.Contains(person.Name, StringComparison.OrdinalIgnoreCase));
            return match?.Name ?? patient;
        }

        private void AddUncovered()
        {
            if (SelectedActivity() is not CareActivityRow activity)
                return;
            using var dialog = new CareUncoveredDialog();
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(activity);
            Run(() => _care.AddUncoveredExpense(activity.Id, dialog.Description, dialog.Amount));
        }

        private void RequestReimbursement()
        {
            if (SelectedQueueActivity() is not CareQueueActivity activity || activity.Ready <= 0)
                return;
            var accounts = _accounts.GetAllAccounts().ToList();
            if (accounts.Count == 0)
            {
                MessageBox.Show(FindForm(), "Add an account before requesting a reimbursement.", "Health Care", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new CareRequestDialog(accounts, activity.Ready);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            RequestAmount(activity.ActivityId, activity.Date, dialog.AccountId, dialog.Amount, dialog.RequestedOn);
        }

        internal void RequestAmount(Guid activityId, DateTime occurredOn, Guid accountId, decimal amount, DateTime requestedOn)
        {
            Keep(activityId, occurredOn);
            _keepQueueActivity = activityId;
            Run(() => _keepRequest = _care.RequestReimbursement(activityId, accountId, amount, requestedOn));
        }

        private void Reconcile()
        {
            if (SelectedRequest() is not { Kind: CareQueueKind.Requested, RequestId: Guid requestId } request)
                return;
            var (from, through) = ReimbursementWindow(request.RequestedOn ?? request.Date);
            var accounts = _accounts.GetAllAccounts()
                .GroupBy(account => account.Id)
                .Select(group => group.First())
                .ToList();
            var names = accounts.ToDictionary(account => account.Id, account => account.Name ?? "");
            _accountNames ??= names;
            using var dialog = new CareTransactionDialog(
                (rangeStart, rangeEnd, accountId) => LoadPaymentChoices(rangeStart, rangeEnd, accountId, names),
                from,
                through,
                accounts,
                canLink: true,
                selectedAccountId: request.AccountId,
                captureAmount: false,
                title: "Reconcile Reimbursement");
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            Keep(request.ActivityId, request.Date);
            _keepQueueActivity = request.ActivityId;
            _keepRequest = requestId;
            _keepDeposit = dialog.TransactionId;
            Run(() => _care.Reconcile(requestId, dialog.TransactionId, dialog.TransactionAmount));
        }

        private void ApplyToActivity()
        {
            if (SelectedRecord() is not CareReimbursementRecord record || record.Unaccounted <= 0)
                return;
            var ready = _screen.Queue.Where(row => row.Kind == CareQueueKind.ReadyToReimburse).ToList();
            if (ready.Count == 0)
            {
                MessageBox.Show(FindForm(), "No activity has an amount ready to reimburse.", "Health Care", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new CareApplyDepositDialog(ready, record.Unaccounted);
            if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                return;
            _keepDeposit = record.TransactionId;
            Run(() => _care.ApplyUnaccounted(record.TransactionId, dialog.ActivityId, dialog.Amount, record.Received));
        }

        private void ImportFile(string path)
        {
            try
            {
                var sheet = _care.ReadClaimFile(path);
                if (sheet.Rows.Count == 0)
                {
                    MessageBox.Show(FindForm(), "The file did not contain any claims.", "Health Care", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var map = _care.GetClaimColumnMap(sheet.Headers) ?? _care.SuggestClaimColumnMap(sheet.Headers);
                using var dialog = new CareClaimColumnMapDialog(sheet, map);
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK)
                    return;

                _care.SaveClaimColumnMap(dialog.Map);
                var result = _care.ImportClaims(sheet, dialog.Map);
                Reload();
                _unattachedHint.Text = $"Added {result.Added}, updated {result.Updated}. Right-click a row to create an activity or link it to an existing one.";
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                MessageBox.Show(FindForm(), ex.Message, "Health Care", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void Run(Action action)
        {
            try
            {
                action();
                Reload(keepSelection: false);
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(FindForm(), ex.Message, "Health Care", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void Reload(bool keepSelection = true)
        {
            if (_loading)
                return;
            _loading = true;
            _suspend = true;
            _transactionsLoaded = false;
            _accountNames = null;
            try
            {
                if (keepSelection)
                    Remember();
                _screen = _care.Load();
                if (_screen.Payments.Count > 0)
                {
                    RefreshTransactions();
                    var signs = _transactionIndex.ToDictionary(pair => pair.Key, pair => pair.Value.Amount);
                    if (_care.AlignPaymentSigns(signs))
                        _screen = _care.Load();
                }

                foreach (var row in _screen.Queue)
                {
                    var requested = row.AccountId is Guid accountId ? AccountName(accountId) : "";
                    CareDeposit? received = row.TransactionId is Guid transactionId ? Deposit(transactionId) : null;
                    row.Account = AccountToShow(requested, received?.Account);
                    row.DepositOn = received?.Date;
                }

                Bind(_years, _screen.Years.ToList(), keep: null, item => Guid.Empty, nameof(CareYearRow.Year));
                SelectKeptYear();
                Bind(_unattached, _screen.Claims.Where(claim => claim.ActivityId is null).ToList(), _keepUnattached, item => item.Id, nameof(CareClaim.ServiceDate));
                Bind(_queue, _screen.QueueActivities.ToList(), _keepQueueActivity, item => item.ActivityId, nameof(CareQueueActivity.Date));
                var deposits = _care.ReimbursementDeposits(Deposit).ToList();
                foreach (var record in deposits)
                    record.Account = AccountToShow(AccountName(record.TargetAccountId), record.Account);
                Bind(_records, deposits, _keepDeposit, item => item.TransactionId, nameof(CareReimbursementRecord.Date));
                _unattachedHint.Text = UnattachedHintText;
            }
            finally
            {
                _suspend = false;
                _loading = false;
            }

            ShowActivities();
            ShowQueueRequests();
            ShowRecordActivities();
        }

        private void ShowActivities()
        {
            if (_loading)
                return;
            _suspend = true;
            try
            {
                var year = SelectedYear();
                var rows = _screen.Activities
                    .Where(activity => year is int value && activity.Date.Year == value)
                    .ToList();
                if (_keepActivity is Guid kept && rows.All(activity => activity.Id != kept))
                    _keepActivity = null;
                Bind(_activities, rows, _keepActivity, item => item.Id, nameof(CareActivityRow.Date));
                if (_activities.CurrentRow?.DataBoundItem is not CareActivityRow
                    && _activities.Rows.Count > 0
                    && _activities.Rows[0].Cells.Count > 0)
                    _activities.CurrentCell = _activities.Rows[0].Cells[0];
            }
            finally
            {
                _suspend = false;
            }

            _keepYear = SelectedYear() ?? _keepYear;
            if (SelectedActivity() is CareActivityRow selected)
                _keepActivity = selected.Id;
            ShowDetail();
        }

        private void SelectKeptYear()
        {
            var available = _screen.Years.Select(row => row.Year).ToList();
            var year = _keepYear is int kept && available.Contains(kept)
                ? kept
                : available.Count == 0 ? (int?)null : available.Max();
            if (year is not int selected)
                return;
            foreach (DataGridViewRow row in _years.Rows)
            {
                if (row.DataBoundItem is CareYearRow item && item.Year == selected && row.Cells.Count > 0)
                {
                    _years.CurrentCell = row.Cells[0];
                    _keepYear = selected;
                    return;
                }
            }
        }

        private void Keep(CareActivity activity) => Keep(activity.Id, activity.OccurredOn);

        private void Keep(CareActivityRow row) => Keep(row.Id, row.Date);

        private void Keep(Guid activityId)
        {
            var row = _screen.Activities.FirstOrDefault(activity => activity.Id == activityId);
            if (row is not null)
                Keep(row);
            else
                _keepActivity = activityId;
        }

        private void Keep(Guid activityId, DateTime occurredOn)
        {
            _keepActivity = activityId;
            _keepYear = occurredOn.Year;
        }

        private void ShowDetail()
        {
            if (_loading)
                return;
            _suspend = true;
            try
            {
                var activityId = SelectedActivity()?.Id;
                var selected = SelectedActivity();
                _noClaim.Enabled = selected is not null;
                _noClaim.Checked = selected is { ExpectsClaim: false };
                Bind(_claims, _screen.Claims.Where(claim => claim.ActivityId == activityId).ToList(), _keepClaim, item => item.Id, nameof(CareClaim.ServiceDate));
                Bind(_payments, PaymentRows(activityId).ToList(), _keepPayment, item => item.Id, nameof(PaymentRow.Date));
                Bind(_uncovered, _screen.Uncovered.Where(expense => activityId is Guid id && expense.ActivityId == id).ToList(), _keepUncovered, item => item.Id, defaultProperty: null);
            }
            finally
            {
                _suspend = false;
            }

            UpdateActions();
        }

        private void ShowQueueRequests()
        {
            if (_loading)
                return;
            _suspend = true;
            try
            {
                if (_queue.CurrentRow?.DataBoundItem is not CareQueueActivity
                    && _queue.Rows.Count > 0
                    && _queue.Rows[0].Cells.Count > 0)
                    _queue.CurrentCell = _queue.Rows[0].Cells[0];
                var requests = SelectedQueueActivity()?.Requests.ToList() ?? [];
                Bind(_queueRequests, requests, _keepRequest, item => item.RequestId ?? Guid.Empty, nameof(CareQueueRow.RequestedOn));
            }
            finally
            {
                _suspend = false;
            }

            UpdateActions();
        }

        private void ShowRecordActivities()
        {
            if (_loading)
                return;
            _suspend = true;
            try
            {
                var lines = SelectedRecord()?.Activities.ToList() ?? [];
                Bind(_recordActivities, lines, keep: null, item => item.RequestId, nameof(CareReimbursementActivity.Date));
            }
            finally
            {
                _suspend = false;
            }

            UpdateActions();
        }

        private CareDeposit? Deposit(Guid transactionId)
        {
            var posted = _transactions.GetPosted(transactionId);
            if (posted is null)
                return null;
            return new CareDeposit(posted.Date, AccountName(posted.AccountId), posted.Amount);
        }

        private IEnumerable<PaymentRow> PaymentRows(Guid? activityId)
        {
            if (activityId is not Guid id)
                yield break;
            if (_screen.Payments.Any(payment => payment.ActivityId == id))
                RefreshTransactions();
            foreach (var payment in _screen.Payments.Where(payment => payment.ActivityId == id))
            {
                _transactionIndex.TryGetValue(payment.TransactionId, out var choice);
                yield return new PaymentRow
                {
                    Id = payment.Id,
                    Date = choice?.Date,
                    Account = choice?.Account ?? "",
                    Description = choice?.Description ?? "Transaction",
                    Amount = payment.Amount
                };
            }
        }

        private static (DateTime From, DateTime Through) PaymentWindow(DateTime? visit)
        {
            if (visit is not DateTime date || date == default)
                return (DateTime.Today.AddDays(-30), DateTime.Today);
            return (date.Date.AddDays(-14), date.Date.AddDays(60));
        }

        internal static string AccountToShow(string requested, string? received) =>
            string.IsNullOrEmpty(received) ? requested : received;

        internal static (DateTime From, DateTime Through) ReimbursementWindow(DateTime? requested)
        {
            var from = requested is DateTime date && date != default ? date.Date : DateTime.Today;
            var twoWeeks = from.AddDays(14);
            var through = twoWeeks < DateTime.Today ? twoWeeks : DateTime.Today;
            if (through < from)
                through = from;
            return (from, through);
        }

        private List<CareTransactionChoice> LoadPaymentChoices(
            DateTime from,
            DateTime through,
            Guid? accountId,
            IReadOnlyDictionary<Guid, string> names)
        {
            var start = from.Date;
            var end = through.Date.AddDays(1).AddTicks(-1);
            if (end < start)
                (start, end) = (end.Date, start.Date.AddDays(1).AddTicks(-1));
            var posted = _transactions.GetPostedActivity(start, end, accountId);
            return posted.Posted
                .Concat<PostedTransaction>(posted.Transfers)
                .GroupBy(item => item.Id)
                .Select(group => group.First())
                .Select(item => new CareTransactionChoice
                {
                    TransactionId = item.Id,
                    AccountId = item.AccountId,
                    Date = item.Date,
                    Account = names.TryGetValue(item.AccountId, out var name) ? name : "",
                    Description = item.Description ?? "",
                    Amount = item.Amount,
                    AlreadyApplied = AppliedByTransaction().GetValueOrDefault(item.Id)
                })
                .ToList();
        }

        private Dictionary<Guid, decimal> AppliedByTransaction() =>
            _screen.Payments
                .GroupBy(payment => payment.TransactionId)
                .ToDictionary(
                    group => group.Key,
                    group => CarePaymentAllocation.Cents(group.Sum(payment => payment.Amount)));

        private IReadOnlyList<CarePaymentAuditRow> AuditActivities(DateTime from, DateTime through) =>
            _care.OverAppliedPayments(from, through, ChargeAmount)
                .Select(problem =>
                {
                    var transaction = DescribeTransaction(problem.TransactionId);
                    return new CarePaymentAuditRow
                    {
                        Activities = string.Join("; ", problem.Activities),
                        Date = transaction?.Date,
                        Account = transaction?.Account ?? "",
                        Description = transaction?.Description ?? "Transaction",
                        Charge = problem.TransactionAmount,
                        Applied = problem.Applied
                    };
                })
                .ToList();

        private decimal? ChargeAmount(Guid transactionId) => DescribeTransaction(transactionId)?.Amount;

        private CareTransactionChoice? DescribeTransaction(Guid transactionId)
        {
            if (_transactionIndex.TryGetValue(transactionId, out var known))
                return known;
            var posted = _transactions.GetPosted(transactionId);
            if (posted is null)
                return null;
            return new CareTransactionChoice
            {
                TransactionId = posted.Id,
                AccountId = posted.AccountId,
                Date = posted.Date,
                Account = AccountName(posted.AccountId),
                Description = posted.Description ?? "",
                Amount = posted.Amount
            };
        }

        private void RefreshTransactions()
        {
            if (_transactionsLoaded)
                return;

            var names = AccountNames();
            var posted = _transactions.GetPostedActivity(DateTime.MinValue, DateTime.MaxValue);
            _transactionIndex = posted.Posted
                .Concat<PostedTransaction>(posted.Transfers)
                .GroupBy(item => item.Id)
                .Select(group => group.First())
                .ToDictionary(
                    item => item.Id,
                    item => new CareTransactionChoice
                    {
                        TransactionId = item.Id,
                        AccountId = item.AccountId,
                        Date = item.Date,
                        Account = names.TryGetValue(item.AccountId, out var name) ? name : "",
                        Description = item.Description ?? "",
                        Amount = item.Amount
                    });
            _transactionsLoaded = true;
        }

        private Dictionary<Guid, string> AccountNames()
        {
            if (_accountNames is not null)
                return _accountNames;

            _accountNames = _accounts.GetAllAccounts()
                .GroupBy(account => account.Id)
                .ToDictionary(group => group.Key, group => group.First().Name ?? "");
            return _accountNames;
        }

        private string AccountName(Guid accountId) =>
            AccountNames().TryGetValue(accountId, out var name) ? name : "";

        private void Remember()
        {
            _keepYear = SelectedYear() ?? _keepYear;
            _keepActivity = SelectedActivity()?.Id ?? _keepActivity;
            _keepClaim = SelectedClaim()?.Id;
            _keepUnattached = SelectedUnattached()?.Id;
            _keepPayment = SelectedPayment()?.Id;
            _keepUncovered = SelectedUncovered()?.Id;
            _keepQueueActivity = SelectedQueueActivity()?.ActivityId ?? _keepQueueActivity;
            _keepRequest = SelectedRequest()?.RequestId;
            _keepDeposit = SelectedRecord()?.TransactionId;
        }

        private void UpdateActions()
        {
            var activity = SelectedActivity();
            _deleteActivity.Enabled = activity is not null;
            _noClaim.Enabled = activity is not null;
            _unlinkClaim.Enabled = SelectedClaim() is not null;
            _linkPayment.Enabled = true;
            _editPayment.Enabled = SelectedPayment() is not null;
            _removePayment.Enabled = SelectedPayment() is not null;
            _addUncovered.Enabled = activity is not null;
            _removeUncovered.Enabled = SelectedUncovered() is not null;
            _request.Enabled = SelectedQueueActivity()?.Ready > 0;
            _reconcile.Enabled = SelectedRequest()?.Kind == CareQueueKind.Requested;
            _removeRequest.Enabled = SelectedRequest()?.RequestId is Guid;
            _applyToActivity.Enabled = SelectedRecord() is { Unaccounted: > 0 };
        }

        private int? SelectedYear() => (_years.CurrentRow?.DataBoundItem as CareYearRow)?.Year;

        private CareActivityRow? SelectedActivity() => _activities.CurrentRow?.DataBoundItem as CareActivityRow;
        private CareClaim? SelectedClaim() => _claims.CurrentRow?.DataBoundItem as CareClaim;
        private CareClaim? SelectedUnattached() => _unattached.CurrentRow?.DataBoundItem as CareClaim;
        private PaymentRow? SelectedPayment() => _payments.CurrentRow?.DataBoundItem as PaymentRow;
        private CareUncoveredExpense? SelectedUncovered() => _uncovered.CurrentRow?.DataBoundItem as CareUncoveredExpense;
        private CareQueueActivity? SelectedQueueActivity() => _queue.CurrentRow?.DataBoundItem as CareQueueActivity;
        private CareQueueRow? SelectedRequest() => _queueRequests.CurrentRow?.DataBoundItem as CareQueueRow;
        private CareReimbursementRecord? SelectedRecord() => _records.CurrentRow?.DataBoundItem as CareReimbursementRecord;

        private void EnableDrop(Control target)
        {
            target.AllowDrop = true;
            target.DragEnter += OnDrag;
            target.DragOver += OnDrag;
            target.DragDrop += OnDrop;
        }

        private static void OnDrag(object? sender, DragEventArgs e)
        {
            e.Effect = DroppedCsv(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDrop(object? sender, DragEventArgs e)
        {
            var path = DroppedCsv(e);
            if (path is null)
                return;
            e.Effect = DragDropEffects.Copy;
            BeginInvoke(() => ImportFile(path));
        }

        private static string? DroppedCsv(DragEventArgs e)
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files)
                return null;
            var csv = files.Where(file => Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase)).ToList();
            return csv.Count == 1 ? csv[0] : null;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            LayoutSplits();
        }

        private void LayoutSplits()
        {
            if (_splitsReady || _layingOut)
                return;
            _layingOut = true;
            try
            {
                if (!ApplySplit(_yearSplit, 1, 3, 120))
                    return;
                if (!ApplySplit(_bandSplit, 1, 1, 120))
                    return;
                if (!ApplySplit(_claimSplit, 1, 2, 120))
                    return;
                if (!ApplySplit(_paymentSplit, 1, 1, 120))
                    return;
                ApplySplit(_queueSplit, 1, 1, 120);
                ApplySplit(_recordSplit, 1, 1, 120);
                if (Visible)
                    _splitsReady = true;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private static bool ApplySplit(SplitContainer split, int leadingParts, int trailingParts, int min)
        {
            var span = split.Orientation == Orientation.Horizontal ? split.Height : split.Width;
            var available = span - split.SplitterWidth;
            if (available < Math.Max(200, min * 2))
                return false;

            var leading = available * leadingParts / (leadingParts + trailingParts);
            leading = Math.Clamp(leading, min, available - min);
            try
            {
                var high = Math.Max(split.Panel1MinSize, available - split.Panel2MinSize);
                var bridge = Math.Clamp(leading, split.Panel1MinSize, high);
                if (split.SplitterDistance != bridge)
                    split.SplitterDistance = bridge;
                split.Panel1MinSize = min;
                split.Panel2MinSize = min;
                if (split.SplitterDistance != leading)
                    split.SplitterDistance = leading;
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static SplitContainer Splitter(Orientation orientation, string name)
        {
            var split = new SplitContainer
            {
                Name = name,
                Dock = DockStyle.Fill,
                Orientation = orientation
            };
            SplitContainerUtil.MakeSplitterVisible(split, 8);
            return split;
        }

        private static void Host(Control panel, Control section)
        {
            panel.Padding = new Padding(4);
            section.Dock = DockStyle.Fill;
            section.Margin = Padding.Empty;
            panel.Controls.Add(section);
        }

        private static TabPage Page(string title, Control content)
        {
            var page = new TabPage(title)
            {
                Name = title.Replace(" ", ""),
                BackColor = Color.White,
                Padding = new Padding(4),
                UseVisualStyleBackColor = false
            };
            content.Dock = DockStyle.Fill;
            page.Controls.Add(content);
            return page;
        }

        private static Control Section(string? title, string hint, DataGridView grid, Control? buttons)
        {
            return Section(title, Hint(hint), grid, buttons);
        }

        private static Control Section(string? title, Label hint, DataGridView grid, Control? buttons)
        {
            grid.Dock = DockStyle.Fill;
            var host = new Panel { BackColor = Color.White };
            host.Controls.Add(grid);
            if (buttons is not null)
                host.Controls.Add(buttons);
            host.Controls.Add(hint);
            if (!string.IsNullOrEmpty(title))
            {
                host.Controls.Add(new FittingLabel
                {
                    Text = title,
                    Dock = DockStyle.Top,
                    Padding = new Padding(4, 6, 4, 8),
                    Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                });
            }

            return host;
        }

        private static Label Hint(string text) => new FittingLabel
        {
            Text = text,
            Dock = DockStyle.Top,
            Padding = new Padding(4, 0, 4, 4),
            ForeColor = Color.FromArgb(80, 80, 80)
        };

        /// <summary>
        /// Wraps to the band width and grows so the whole note stays visible.
        /// </summary>
        private sealed class FittingLabel : Label
        {
            private int _fittedWidth;
            private bool _fitting;

            public FittingLabel()
            {
                AutoSize = false;
                UseMnemonic = false;
            }

            protected override void OnTextChanged(EventArgs e)
            {
                base.OnTextChanged(e);
                Fit();
            }

            protected override void OnFontChanged(EventArgs e)
            {
                base.OnFontChanged(e);
                Fit();
            }

            protected override void OnPaddingChanged(EventArgs e)
            {
                base.OnPaddingChanged(e);
                Fit();
            }

            protected override void OnSizeChanged(EventArgs e)
            {
                base.OnSizeChanged(e);
                if (Width != _fittedWidth)
                    Fit();
            }

            private void Fit()
            {
                if (_fitting || string.IsNullOrEmpty(Text))
                    return;
                _fitting = true;
                var width = ClientSize.Width - Padding.Horizontal;
                Size size;
                if (width <= 8)
                {
                    size = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
                else
                {
                    _fittedWidth = Width;
                    size = TextRenderer.MeasureText(
                        Text,
                        Font,
                        new Size(width, int.MaxValue),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                }

                var height = Math.Max(size.Height, Font.Height) + Padding.Vertical + 4;
                var changed = Height != height;
                if (changed)
                    Height = height;
                _fitting = false;
                if (changed)
                    Parent?.PerformLayout();
            }
        }

        private static FlowLayoutPanel ButtonBar(params Control[] buttons)
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(4, 4, 4, 4),
                BackColor = Color.White
            };
            foreach (var button in buttons)
            {
                button.Margin = new Padding(0, 0, 8, 0);
                bar.Controls.Add(button);
            }

            return bar;
        }

        private static void AddClaimColumns(DataGridView grid)
        {
            grid.Columns.AddRange(
                Date(nameof(CareClaim.ServiceDate), "Service date"),
                Column(nameof(CareClaim.Patient), "Patient"),
                Fill(nameof(CareClaim.Provider), "Provider"),
                Column(nameof(CareClaim.Status), "Status"),
                Money(nameof(CareClaim.Billed), "Billed"),
                Money(nameof(CareClaim.PlanPaid), "Plan paid"),
                Money(nameof(CareClaim.PatientResponsibility), "Patient responsibility"));
        }

        private static void Bind<T>(DataGridView grid, IList<T> rows, Guid? keep, Func<T, Guid> id, string? defaultProperty)
        {
            var sortedName = grid.SortedColumn?.DataPropertyName;
            var sortOrder = grid.SortOrder;
            grid.DataSource = new SortableBindingList<T>(rows, (property, direction) =>
            {
                return Comparer<T>.Create((left, right) =>
                {
                    if (direction == ListSortDirection.Descending)
                        (left, right) = (right, left);
                    return CompareValues(property.GetValue(left), property.GetValue(right));
                });
            });

            var propertyName = sortOrder == SortOrder.None ? defaultProperty : sortedName;
            var nextDirection = sortOrder == SortOrder.Descending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
            if (!string.IsNullOrEmpty(propertyName)
                && grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(column => column.DataPropertyName == propertyName) is { } sortColumn)
            {
                grid.Sort(sortColumn, nextDirection);
            }

            if (keep is null || keep == Guid.Empty)
                return;
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.DataBoundItem is T item && id(item) == keep && row.Cells.Count > 0)
                {
                    grid.CurrentCell = row.Cells[0]!;
                    return;
                }
            }
        }

        private static int CompareValues(object? left, object? right)
        {
            if (left is null && right is null)
                return 0;
            if (left is null)
                return -1;
            if (right is null)
                return 1;
            if (left is string text && right is string other)
                return string.Compare(text, other, StringComparison.OrdinalIgnoreCase);
            if (left is IComparable comparable && right.GetType() == left.GetType())
                return comparable.CompareTo(right);
            return string.Compare(left.ToString(), right.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        private static DataGridView Grid(string name)
        {
            var grid = new DataGridView
            {
                Name = name,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            DataGridViewUtil.EnableDoubleBuffering(grid);
            grid.ColumnAdded += (_, e) => FitHeader(grid, e.Column);
            grid.HandleCreated += (_, _) => FitHeaders(grid);
            grid.FontChanged += (_, _) => FitHeaders(grid);
            return grid;
        }

        private static void FitHeaders(DataGridView grid)
        {
            foreach (DataGridViewColumn column in grid.Columns)
                FitHeader(grid, column);
        }

        private static void FitHeader(DataGridView grid, DataGridViewColumn column)
        {
            var font = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
            var needed = TextWidth(column.HeaderText, font);
            if (column.DefaultCellStyle.Format == "c2"
                && ((grid.Name == "Activities" && column.DataPropertyName is nameof(CareActivityRow.Cost) or nameof(CareActivityRow.Paid))
                    || grid.Name is "ReimbursementRecords" or "ReimbursementActivities" or "ReimbursementRequests" or "ReimbursementQueue"))
                needed = Math.Max(needed, TextWidth((-99999.99m).ToString("C2"), font));
            if (column.MinimumWidth < needed)
                column.MinimumWidth = needed;
        }

        private static int TextWidth(string text, Font font) =>
            TextRenderer.MeasureText(
                text,
                font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + 24;

        private static DataGridViewTextBoxColumn Column(string property, string header) => new()
        {
            DataPropertyName = property,
            HeaderText = header,
            Name = property,
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.Automatic,
            FillWeight = 80
        };

        private static DataGridViewTextBoxColumn Fill(string property, string header)
        {
            var column = Column(property, header);
            column.FillWeight = 160;
            return column;
        }

        private static DataGridViewTextBoxColumn Money(string property, string header)
        {
            var column = Column(property, header);
            column.DefaultCellStyle.Format = "c2";
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.FillWeight = 70;
            return column;
        }

        private static DataGridViewTextBoxColumn ActivityAmount(string property, string header)
        {
            var column = Money(property, header);
            column.FillWeight = 140;
            return column;
        }

        private static DataGridViewTextBoxColumn Date(string property, string header)
        {
            var column = Column(property, header);
            column.DefaultCellStyle.Format = "d";
            column.FillWeight = 70;
            return column;
        }

        private sealed class PaymentRow
        {
            public Guid Id { get; init; }
            public DateTime? Date { get; init; }
            public string Account { get; init; } = "";
            public string Description { get; init; } = "";
            public decimal Amount { get; init; }
        }
    }
}
